using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GeminiNekoPet.Services;

public sealed class AnimationClip
{
    public string Name { get; set; } = "";
    public string Label { get; set; } = "";
    public double Fps { get; set; } = 18;
    public bool Loop { get; set; } = true;
    public bool PingPong { get; set; } = false;
    public bool IsCoreResident { get; internal set; }
    public List<string> FramePaths { get; } = new();

    // Only populated for CoreResident clips (idle / walk / lifted, with identical mirrored frames deduplicated!)
    internal volatile byte[]?[]? CorePixelFrames;
    internal volatile int CoreDecodedWidth;
    internal volatile bool CoreFullyLoaded;

    public bool HasMultiFrame => FramePaths.Count >= 2;
    public int TotalFrameCount => FramePaths.Count;
    public bool HasCoreFirstFrame => CorePixelFrames is { Length: > 0 } arr && Volatile.Read(ref arr[0]) != null;
    public int DurationMs => TotalFrameCount > 0 ? (int)Math.Round(TotalFrameCount * 1000.0 / Math.Max(1.0, Fps)) : 0;
}

/// <summary>
/// DPI-aware HD frame streaming manager:
/// - Dynamically matches target render resolution (336x363 up to native 480x518 HD) based on current Scale x DPI.
/// - Single reusable WriteableBitmap surface (1 GPU/MIL texture total, zero wpfgfx bloat).
/// - Core clips (idle, walk, lifted) stay resident as deduplicated managed byte[] (only ~84 unique frames!).
/// - All one-shot emotes stream through a SINGLE reusable 8-slot ring buffer (~4-8 MB total) with instant cancellation.
/// </summary>
public sealed class AnimationManager : IDisposable
{
    private const int SourceWidth = 480;
    private const int SourceHeight = 518;
    private const int RingSize = 8;
    private const int RingMask = RingSize - 1;
    private const int MaxAhead = 5;

    private static readonly HashSet<string> CoreClipNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "idle", "walk", "lifted"
    };

    private readonly string _animRoot;
    private readonly Dictionary<string, AnimationClip> _clips = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _stateLock = new();

    private byte[][] _ringBuffers = new byte[RingSize][];
    private readonly object[] _slotLocks = new object[RingSize];
    private readonly int[] _slotFrameIdx = new int[RingSize];
    private readonly ManualResetEventSlim _consumerAdvanced = new(false);

    // Zero-alloc reusable UI-thread crossfade buffers (used only during 4-5 frame action transitions!)
    private byte[] _blendFromBuffer = Array.Empty<byte>();
    private byte[] _blendOutBuffer = Array.Empty<byte>();
    private bool _hasBlendSource = false;

    private CancellationTokenSource? _corePreloadCts;
    private CancellationTokenSource? _streamCts;
    private volatile string? _streamingClipName;
    private int _streamGeneration = 0;
    private int _playHead = 0;

    public int FrameWidth { get; private set; } = 360;
    public int FrameHeight { get; private set; } = 389;
    public int FrameStride => FrameWidth * 4;
    public int FrameByteLength => FrameStride * FrameHeight;

    public string AnimationsDirectory => _animRoot;
    public IReadOnlyDictionary<string, AnimationClip> Clips => _clips;

    public AnimationManager()
    {
        _animRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "animations");
        for (int i = 0; i < RingSize; i++)
            _slotLocks[i] = new object();
        AllocateRingBuffers();
    }

    private void AllocateRingBuffers()
    {
        int bytes = FrameByteLength;
        for (int i = 0; i < RingSize; i++)
        {
            lock (_slotLocks[i])
            {
                _ringBuffers[i] = new byte[bytes];
                _slotFrameIdx[i] = -1;
            }
        }
        _blendFromBuffer = new byte[bytes];
        _blendOutBuffer = new byte[bytes];
        _hasBlendSource = false;
    }

    /// <summary>
    /// Captures the currently displayed canvas pixels as the starting frame for a smooth crossfade transition (0ms normal overhead).
    /// </summary>
    public void CaptureBlendSource(WriteableBitmap canvas)
    {
        int w = FrameWidth, h = FrameHeight;
        int stride = w * 4;
        if (canvas.PixelWidth != w || canvas.PixelHeight != h || _blendFromBuffer.Length != stride * h)
        {
            _hasBlendSource = false;
            return;
        }
        canvas.CopyPixels(_blendFromBuffer, stride, 0);
        _hasBlendSource = true;
    }

    public void ClearBlendSource()
    {
        _hasBlendSource = false;
    }

    /// <summary>
    /// Updates decode resolution to match current Scale x DPI (clamped 336..480px wide, crisp 1:1 native HD!).
    /// Returns true if resolution actually changed.
    /// </summary>
    public bool SetTargetResolution(int desiredWidth)
    {
        int w = Math.Clamp((desiredWidth + 3) & ~3, 336, SourceWidth);
        int h = (int)Math.Round(w * (double)SourceHeight / SourceWidth);
        if (w == FrameWidth && h == FrameHeight) return false;

        CancelAllWorkers();
        lock (_stateLock)
        {
            FrameWidth = w;
            FrameHeight = h;
            AllocateRingBuffers();
            foreach (var clip in _clips.Values)
            {
                if (clip.IsCoreResident)
                {
                    clip.CorePixelFrames = null;
                    clip.CoreFullyLoaded = false;
                    clip.CoreDecodedWidth = 0;
                }
            }
        }

        // Decode idle frame 0 synchronously (~1.5ms) so resize never flashes blank, then stream rest in background!
        DecodeIdleFirstFrameSync();
        PreloadCoreClipsAsync();
        return true;
    }

    public void ReloadAll()
    {
        CancelAllWorkers();
        lock (_stateLock)
        {
            _streamingClipName = null;
            _clips.Clear();
        }
        Directory.CreateDirectory(_animRoot);

        var metaMap = new Dictionary<string, (string Label, double Fps, bool Loop, bool PingPong, string Folder)>(StringComparer.OrdinalIgnoreCase);
        double defaultFps = 18;
        string manifestPath = Path.Combine(_animRoot, "animations.json");
        if (File.Exists(manifestPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
                if (doc.RootElement.TryGetProperty("defaultFps", out var df))
                    defaultFps = Math.Clamp(df.GetDouble(), 1, 60);
                if (doc.RootElement.TryGetProperty("clips", out var clipsEl) && clipsEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in clipsEl.EnumerateObject())
                    {
                        var v = prop.Value;
                        string label = v.TryGetProperty("label", out var lb) ? (lb.GetString() ?? prop.Name) : prop.Name;
                        double fps = v.TryGetProperty("fps", out var fp) ? Math.Clamp(fp.GetDouble(), 1, 60) : defaultFps;
                        bool loop = !v.TryGetProperty("loop", out var lp) || lp.GetBoolean();
                        bool pingPong = v.TryGetProperty("pingPong", out var pp) && pp.GetBoolean();
                        string folder = v.TryGetProperty("folder", out var fd) ? (fd.GetString() ?? prop.Name) : prop.Name;
                        metaMap[prop.Name] = (label, fps, loop, pingPong, folder);
                    }
                }
            }
            catch { }
        }

        foreach (var dir in Directory.GetDirectories(_animRoot))
        {
            string name = Path.GetFileName(dir);
            if (!metaMap.ContainsKey(name))
                metaMap[name] = (name, defaultFps, true, false, name);
        }

        foreach (var kv in metaMap)
        {
            string key = kv.Key;
            var meta = kv.Value;
            string folderPath = Path.Combine(_animRoot, meta.Folder);
            if (!Directory.Exists(folderPath)) continue;

            var frameFiles = Directory.GetFiles(folderPath)
                .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (frameFiles.Count == 0) continue;

            var clip = new AnimationClip
            {
                Name = key,
                Label = meta.Label,
                Fps = meta.Fps,
                Loop = meta.Loop,
                PingPong = meta.PingPong,
                IsCoreResident = CoreClipNames.Contains(key)
            };
            clip.FramePaths.AddRange(frameFiles);
            _clips[key] = clip;
        }

        DecodeIdleFirstFrameSync();
        PreloadCoreClipsAsync();
    }

    private void DecodeIdleFirstFrameSync()
    {
        if (_clips.TryGetValue("idle", out var idleClip) && idleClip.FramePaths.Count > 0)
        {
            int w = FrameWidth, h = FrameHeight;
            var arr = new byte[]?[idleClip.FramePaths.Count];
            var firstBuf = new byte[w * h * 4];
            if (DecodePngIntoBuffer(idleClip.FramePaths[0], firstBuf, w, h))
                arr[0] = firstBuf;
            idleClip.CorePixelFrames = arr;
            idleClip.CoreDecodedWidth = w;
        }
    }

    private void PreloadCoreClipsAsync()
    {
        var cts = new CancellationTokenSource();
        int targetW = FrameWidth;
        int targetH = FrameHeight;
        lock (_stateLock)
        {
            _corePreloadCts?.Cancel();
            _corePreloadCts?.Dispose();
            _corePreloadCts = cts;
        }

        var ct = cts.Token;
        _ = Task.Run(() =>
        {
            // Deduplicate identical mirrored frames (e.g., idle's 34 symmetric frames share exact same byte[]!)
            var dedupCache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var name in new[] { "idle", "walk", "lifted" })
            {
                if (ct.IsCancellationRequested) return;
                if (!_clips.TryGetValue(name, out var clip) || clip.FramePaths.Count == 0)
                    continue;
                if (clip.CoreFullyLoaded && clip.CoreDecodedWidth == targetW)
                    continue;

                var arr = clip.CorePixelFrames;
                if (arr == null || arr.Length != clip.FramePaths.Count || clip.CoreDecodedWidth != targetW)
                {
                    arr = new byte[]?[clip.FramePaths.Count];
                    clip.CorePixelFrames = arr;
                    clip.CoreDecodedWidth = targetW;
                }

                for (int i = 0; i < clip.FramePaths.Count; i++)
                {
                    if (ct.IsCancellationRequested) return;
                    var existing = Volatile.Read(ref arr[i]);
                    string hash = ComputeFileHash(clip.FramePaths[i]);
                    if (existing != null)
                    {
                        if (!string.IsNullOrEmpty(hash) && !dedupCache.ContainsKey(hash))
                            dedupCache[hash] = existing;
                        continue;
                    }

                    if (!string.IsNullOrEmpty(hash) && dedupCache.TryGetValue(hash, out var shared))
                    {
                        Volatile.Write(ref arr[i], shared);
                        continue;
                    }

                    var buf = new byte[targetW * targetH * 4];
                    if (DecodePngIntoBuffer(clip.FramePaths[i], buf, targetW, targetH))
                    {
                        Volatile.Write(ref arr[i], buf);
                        if (!string.IsNullOrEmpty(hash))
                            dedupCache[hash] = buf;
                    }
                }
                clip.CoreFullyLoaded = true;
            }
        }, ct);
    }

    private static string ComputeFileHash(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            byte[] hash = SHA256.HashData(fs);
            return Convert.ToHexString(hash);
        }
        catch
        {
            return "";
        }
    }

    public AnimationClip? ResolveClip(string actionName)
    {
        if (string.IsNullOrWhiteSpace(actionName)) actionName = "idle";
        if (_clips.TryGetValue(actionName, out var exact) && exact.TotalFrameCount > 0)
            return exact;

        string? alias = actionName.ToLowerInvariant() switch
        {
            "sleepy" => "sleep",
            "sparkle" => "celebrate",
            "grin" or "poke" => "xd",
            "celebrate" or "xd" => "wave",
            "think" => "idle",
            _ => null
        };
        if (alias != null && _clips.TryGetValue(alias, out var aliased) && aliased.TotalFrameCount > 0)
            return aliased;

        return _clips.TryGetValue("idle", out var idle) ? idle : _clips.Values.FirstOrDefault();
    }

    public void RequestClip(string actionName, Dispatcher uiDispatcher, Action<AnimationClip> onReady)
    {
        var clip = ResolveClip(actionName);
        if (clip == null) return;

        int gen = Interlocked.Increment(ref _streamGeneration);

        if (clip.IsCoreResident && clip.HasCoreFirstFrame && clip.CoreDecodedWidth == FrameWidth)
        {
            CancelEmoteStream();
            onReady(clip);
            return;
        }

        int targetW = FrameWidth;
        int targetH = FrameHeight;
        CancellationTokenSource cts;
        lock (_stateLock)
        {
            _streamCts?.Cancel();
            _streamCts?.Dispose();
            cts = new CancellationTokenSource();
            _streamCts = cts;
            _streamingClipName = clip.Name;
            Volatile.Write(ref _playHead, 0);
            for (int s = 0; s < RingSize; s++)
            {
                lock (_slotLocks[s]) _slotFrameIdx[s] = -1;
            }
            _consumerAdvanced.Set();
        }

        var ct = cts.Token;
        _ = Task.Run(() =>
        {
            try
            {
                int total = clip.FramePaths.Count;
                int readyThreshold = Math.Min(3, total);
                bool signaled = false;

                for (int i = 0; i < total; i++)
                {
                    if (ct.IsCancellationRequested || Volatile.Read(ref _streamGeneration) != gen)
                        return;

                    while (i - Volatile.Read(ref _playHead) >= MaxAhead)
                    {
                        if (ct.IsCancellationRequested || Volatile.Read(ref _streamGeneration) != gen)
                            return;
                        _consumerAdvanced.Reset();
                        if (i - Volatile.Read(ref _playHead) >= MaxAhead)
                            _consumerAdvanced.Wait(25, ct);
                    }

                    int slot = i & RingMask;
                    lock (_slotLocks[slot])
                    {
                        if (ct.IsCancellationRequested || Volatile.Read(ref _streamGeneration) != gen)
                            return;
                        if (_ringBuffers[slot].Length != targetW * targetH * 4)
                            return;
                        if (DecodePngIntoBuffer(clip.FramePaths[i], _ringBuffers[slot], targetW, targetH))
                            _slotFrameIdx[slot] = i;
                    }

                    if (!signaled && i + 1 >= readyThreshold)
                    {
                        signaled = true;
                        uiDispatcher.BeginInvoke(() =>
                        {
                            if (Volatile.Read(ref _streamGeneration) == gen)
                                onReady(clip);
                        });
                    }
                }

                if (!signaled && !ct.IsCancellationRequested && Volatile.Read(ref _streamGeneration) == gen)
                {
                    uiDispatcher.BeginInvoke(() =>
                    {
                        if (Volatile.Read(ref _streamGeneration) == gen)
                            onReady(clip);
                    });
                }
            }
            catch (OperationCanceledException) { }
            catch { }
        }, ct);
    }

    public bool TryBlitFrame(AnimationClip clip, int frameIndex, WriteableBitmap target, Int32Rect dirtyRect, double blendAlpha = 1.0)
    {
        int total = clip.TotalFrameCount;
        if (total == 0) return false;
        int w = FrameWidth, h = FrameHeight;
        if (target.PixelWidth != w || target.PixelHeight != h) return false;
        int stride = w * 4;
        int expectedLen = stride * h;
        int idx = Math.Clamp(frameIndex, 0, total - 1);

        if (clip.IsCoreResident && clip.CoreDecodedWidth == w)
        {
            var arr = clip.CorePixelFrames;
            if (arr == null || arr.Length == 0) return false;
            var pixels = Volatile.Read(ref arr[idx]);
            if (pixels == null)
            {
                for (int i = idx - 1; i >= 0; i--)
                {
                    pixels = Volatile.Read(ref arr[i]);
                    if (pixels != null) break;
                }
            }
            if (pixels == null || pixels.Length != expectedLen) return false;
            WritePixelsWithOptionalBlend(pixels, target, dirtyRect, stride, blendAlpha);
            return true;
        }

        if (!string.Equals(_streamingClipName, clip.Name, StringComparison.OrdinalIgnoreCase))
            return false;

        int slot = idx & RingMask;
        lock (_slotLocks[slot])
        {
            if (_slotFrameIdx[slot] != idx || _ringBuffers[slot].Length != expectedLen)
                return false;
            WritePixelsWithOptionalBlend(_ringBuffers[slot], target, dirtyRect, stride, blendAlpha);
        }

        Volatile.Write(ref _playHead, idx);
        _consumerAdvanced.Set();
        return true;
    }

    private void WritePixelsWithOptionalBlend(byte[] toPixels, WriteableBitmap target, Int32Rect dirtyRect, int stride, double blendAlpha)
    {
        if (!_hasBlendSource || blendAlpha >= 0.995 ||
            _blendFromBuffer.Length != toPixels.Length || _blendOutBuffer.Length != toPixels.Length)
        {
            target.WritePixels(dirtyRect, toPixels, stride, 0);
            return;
        }

        int w = Math.Clamp((int)Math.Round(blendAlpha * 256.0), 0, 256);
        int inv = 256 - w;
        ReadOnlySpan<byte> srcA = _blendFromBuffer;
        ReadOnlySpan<byte> srcB = toPixels;
        Span<byte> dst = _blendOutBuffer;
        for (int i = 0; i < dst.Length; i++)
        {
            dst[i] = (byte)(((srcA[i] * inv + srcB[i] * w) + 128) >> 8);
        }
        target.WritePixels(dirtyRect, _blendOutBuffer, stride, 0);
    }

    public bool HasDedicatedMultiFrame(string actionName)
    {
        return _clips.TryGetValue(actionName, out var clip) && clip.HasMultiFrame;
    }

    public int GetMultiFrameClipCount() => _clips.Values.Count(c => c.HasMultiFrame);

    private void CancelEmoteStream()
    {
        lock (_stateLock)
        {
            _streamCts?.Cancel();
            _streamCts?.Dispose();
            _streamCts = null;
            _streamingClipName = null;
            _consumerAdvanced.Set();
        }
    }

    private void CancelAllWorkers()
    {
        lock (_stateLock)
        {
            _corePreloadCts?.Cancel();
            _corePreloadCts?.Dispose();
            _corePreloadCts = null;
            _streamCts?.Cancel();
            _streamCts?.Dispose();
            _streamCts = null;
            _streamingClipName = null;
            _consumerAdvanced.Set();
        }
    }

    public void Dispose()
    {
        CancelAllWorkers();
        _consumerAdvanced.Dispose();
    }

    private static bool DecodePngIntoBuffer(string path, byte[] destPixels, int targetW, int targetH)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            if (targetW < SourceWidth || targetH < SourceHeight)
            {
                bi.DecodePixelWidth = targetW;
                bi.DecodePixelHeight = targetH;
            }
            bi.StreamSource = fs;
            bi.EndInit();

            BitmapSource src = bi.Format == PixelFormats.Pbgra32
                ? bi
                : new FormatConvertedBitmap(bi, PixelFormats.Pbgra32, null, 0);

            src.CopyPixels(destPixels, targetW * 4, 0);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
