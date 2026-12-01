using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeminiNekoPet.Services;

namespace GeminiNekoPet.Controls;

/// <summary>
/// Ultra-lightweight DPI-aware HD frame-by-frame animation player.
/// Renders ALL animations into ONE single WriteableBitmap matched to current Scale x DPI (up to 480x518 HD!)
/// driven by an exact-FPS DispatcherTimer (18-22Hz instead of 60-165Hz CompositionTarget.Rendering).
/// </summary>
public partial class FrameSequencePlayer : System.Windows.Controls.UserControl
{
    private AnimationManager? _manager;
    private AnimationClip? _activeClip;
    private WriteableBitmap _canvas;
    private Int32Rect _dirtyRect;

    private string _action = "idle";
    private int _frameIndex = 0;
    private int _frameDir = 1;
    private double _frameAccum = 0;
    private double _actionTime = 0;
    private bool _completedFired = false;
    private bool _hasRenderedAnyFrame = false;
    private int _blendStep = 0;
    private int _blendTotal = 0;
    private Action? _onCycleBoundary;

    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastSec = 0;
    private bool _running = false;

    public string CurrentAction => _action;
    public int CurrentFrameIndex => _frameIndex;
    public bool IsPlayingRealSequence => _activeClip != null && _activeClip.HasMultiFrame;

    public event Action<string>? NonLoopClipCompleted;

    public FrameSequencePlayer()
    {
        InitializeComponent();

        _canvas = CreateCanvas(360, 389);
        _dirtyRect = new Int32Rect(0, 0, 360, 389);
        FrameImage.Source = _canvas;

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _timer.Tick += OnTick;

        Loaded += (_, _) => StartLoop();
        Unloaded += (_, _) => StopLoop();
    }

    private static WriteableBitmap CreateCanvas(int w, int h) =>
        new(w, h, 96, 96, PixelFormats.Pbgra32, null);

    public void BindManager(AnimationManager manager)
    {
        _manager = manager;
        SyncCanvasResolution();
        SetAction(_action, forceReload: true);
    }

    public void SyncCanvasResolution(double displayScale = 1.0)
    {
        GroundShadow.Width = Math.Round(96.0 * displayScale);
        GroundShadow.Height = Math.Max(6.0, Math.Round(10.0 * displayScale));

        if (_manager == null) return;
        int w = _manager.FrameWidth;
        int h = _manager.FrameHeight;
        if (_canvas.PixelWidth != w || _canvas.PixelHeight != h)
        {
            _canvas = CreateCanvas(w, h);
            _dirtyRect = new Int32Rect(0, 0, w, h);
            FrameImage.Source = _canvas;
        }
        if (_activeClip != null)
        {
            _manager.TryBlitFrame(_activeClip, _frameIndex, _canvas, _dirtyRect);
        }
    }

    public void StartLoop()
    {
        if (_running) return;
        _running = true;
        _lastSec = _clock.Elapsed.TotalSeconds;
        _timer.Start();
    }

    public void StopLoop()
    {
        if (!_running) return;
        _running = false;
        _timer.Stop();
    }

    public void SetAction(string action, bool forceReload = false)
    {
        action = string.IsNullOrWhiteSpace(action) ? "idle" : action.ToLowerInvariant();
        if (!forceReload && _action == action && _activeClip != null) return;

        _onCycleBoundary = null;
        if (_manager == null) return;

        _manager.RequestClip(action, Dispatcher, clip =>
        {
            ApplyActiveClip(action, clip);
        });
    }

    public void RequestStopAtCycleBoundary(Action onBoundary)
    {
        if (_activeClip == null || !_activeClip.HasMultiFrame || _frameIndex == 0 || _frameIndex >= _activeClip.TotalFrameCount - 1)
        {
            _onCycleBoundary = null;
            onBoundary();
            return;
        }
        _onCycleBoundary = onBoundary;
    }

    public void CancelStopAtCycleBoundary()
    {
        _onCycleBoundary = null;
    }

    private void ApplyActiveClip(string requestedAction, AnimationClip clip)
    {
        string prevAction = _action;
        bool shouldCrossfade = _hasRenderedAnyFrame && _activeClip != null &&
                               !string.Equals(prevAction, requestedAction, StringComparison.OrdinalIgnoreCase);

        if (shouldCrossfade && _manager != null)
        {
            _manager.CaptureBlendSource(_canvas);
            // Smooth 4-frame (~180ms) dissolve for normal action <-> idle, 5-frame (~230ms) from walk/lifted!
            _blendTotal = (prevAction is "walk" or "lifted" || requestedAction is "walk" or "lifted") ? 5 : 4;
            _blendStep = 1;
        }
        else
        {
            _manager?.ClearBlendSource();
            _blendStep = 0;
            _blendTotal = 0;
        }

        _action = requestedAction;
        _activeClip = clip;
        _actionTime = 0;
        // Returning from a completed emote into idle: start at idle frame 1 to avoid a static 2-frame double-hold at frame 0!
        _frameIndex = (shouldCrossfade && requestedAction == "idle" && prevAction != "walk" && prevAction != "lifted" && clip.TotalFrameCount > 2) ? 1 : 0;
        _frameDir = 1;
        _frameAccum = 0;
        _completedFired = false;
        _onCycleBoundary = null;

        double targetFps = clip.HasMultiFrame ? Math.Clamp(clip.Fps, 1.0, 30.0) : 24.0;
        _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(30.0, 1000.0 / targetFps));
        _lastSec = _clock.Elapsed.TotalSeconds;

        double alpha = ComputeBlendAlpha();
        if (_manager != null && _manager.TryBlitFrame(clip, _frameIndex, _canvas, _dirtyRect, alpha))
            _hasRenderedAnyFrame = true;

        if (clip.HasMultiFrame)
        {
            ResetFallbackTransforms();
            ShadowScale.ScaleX = _action == "lifted" ? 0.65 : 1.0;
            ShadowScale.ScaleY = 1.0;
        }
    }

    private double ComputeBlendAlpha()
    {
        if (_blendTotal <= 0 || _blendStep <= 0) return 1.0;
        if (_blendStep >= _blendTotal)
        {
            _blendStep = 0;
            _blendTotal = 0;
            _manager?.ClearBlendSource();
            return 1.0;
        }
        double t = _blendStep / (double)_blendTotal;
        // Smoothstep easing for natural optical dissolve
        return t * t * (3.0 - 2.0 * t);
    }

    private void ResetFallbackTransforms()
    {
        if (MotionTranslate.X != 0) MotionTranslate.X = 0;
        if (MotionTranslate.Y != 0) MotionTranslate.Y = 0;
        if (MotionRotate.Angle != 0) MotionRotate.Angle = 0;
        if (MotionScale.ScaleX != 1.0) MotionScale.ScaleX = 1.0;
        if (MotionScale.ScaleY != 1.0) MotionScale.ScaleY = 1.0;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastSec, 0.001, 0.12);
        _lastSec = now;
        _actionTime += dt;

        if (_activeClip != null && _activeClip.HasMultiFrame && _manager != null)
        {
            int total = _activeClip.TotalFrameCount;
            double frameDuration = 1.0 / Math.Max(1.0, _activeClip.Fps);
            _frameAccum += dt;

            int steps = 0;
            bool advanced = false;
            while (_frameAccum + 0.004 >= frameDuration && steps < 2)
            {
                _frameAccum = Math.Max(0.0, _frameAccum - frameDuration);
                steps++;
                advanced = true;

                int lastIdx = total - 1;
                if (_activeClip.PingPong)
                {
                    _frameIndex += _frameDir;
                    if (_frameIndex >= lastIdx) { _frameIndex = lastIdx; _frameDir = -1; }
                    else if (_frameIndex <= 0) { _frameIndex = 0; _frameDir = 1; }
                }
                else
                {
                    _frameIndex++;
                    if (_frameIndex > lastIdx)
                    {
                        if (_activeClip.Loop)
                        {
                            _frameIndex = 0;
                            if (_onCycleBoundary != null)
                            {
                                var cb = _onCycleBoundary;
                                _onCycleBoundary = null;
                                cb();
                                return;
                            }
                        }
                        else
                        {
                            _frameIndex = lastIdx;
                            if (!_completedFired)
                            {
                                _completedFired = true;
                                NonLoopClipCompleted?.Invoke(_action);
                                return;
                            }
                        }
                    }
                }
            }

            if (advanced)
            {
                if (_blendTotal > 0 && _blendStep > 0) _blendStep++;
                double alpha = ComputeBlendAlpha();
                if (_manager.TryBlitFrame(_activeClip, _frameIndex, _canvas, _dirtyRect, alpha))
                    _hasRenderedAnyFrame = true;
            }
            return;
        }

        double t = now;
        double sx = 1.0, sy = 1.0, rot = 0.0, tx = 0.0, ty = 0.0, sh = 1.0;

        switch (_action)
        {
            case "dizzy":
            {
                tx = Math.Sin(t * 14.0) * 3.0;
                rot = Math.Sin(t * 7.0) * 5.0;
                break;
            }
            case "stretch":
            {
                double p = Math.Sin(Math.Min(1.0, _actionTime / 1.2) * Math.PI);
                sy = 1.0 + p * 0.06;
                sx = 1.0 - p * 0.03;
                ty = -p * 5.0;
                break;
            }
            default:
            {
                double br = Math.Sin(t * 2.1);
                sy = 1.0 + br * 0.014;
                sx = 1.0 - br * 0.008;
                ty = -Math.Max(0, br) * 1.5;
                break;
            }
        }

        MotionScale.ScaleX = sx;
        MotionScale.ScaleY = sy;
        MotionRotate.Angle = rot;
        MotionTranslate.X = tx;
        MotionTranslate.Y = ty;
        ShadowScale.ScaleX = sh;
        ShadowScale.ScaleY = sh;
    }
}
