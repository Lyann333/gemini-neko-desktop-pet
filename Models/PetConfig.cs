using System;
using System.IO;
using System.Text.Json;

namespace GeminiNekoPet.Models;

public class PetConfig
{
    public double Scale { get; set; } = 1.0;          // 0.5 ~ 2.0
    public double BubbleScale { get; set; } = 1.0;    // 0.75 ~ 1.5
    public int BubbleStaySec { get; set; } = 9;       // 4 ~ 25
    public int SpeakIntervalPreset { get; set; } = 2; // 0=Off, 1=2-3m, 2=4-6m, 3=8-12m, 4=15-20m, 5=20-30m
    public string Skin { get; set; } = "purple";      // purple, heterochromia, sleepwear, maid, swimsuit, rainbow, winter
    public string WeatherCity { get; set; } = "Beijing";
    public bool PauseOnBattery { get; set; } = true;
    public bool HideOnFullscreen { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;
    public bool MoodEffectsEnabled { get; set; } = true;
    public bool EnableAutoWalk { get; set; } = true;
    public string AvatarMode { get; set; } = "live2d"; // live2d | bust

    // LLM Settings (optional - works 100% offline without any key)
    public string LlmMode { get; set; } = "offline";  // offline | openai | gemini
    public string LlmEndpoint { get; set; } = "http://localhost:11434/v1/chat/completions";
    public string LlmApiKey { get; set; } = "";
    public string LlmModel { get; set; } = "qwen2.5:3b";

    // Window position & affinity persistence
    public double WindowLeft { get; set; } = -1;
    public double WindowTop { get; set; } = -1;
    public int PatCount { get; set; } = 0;
    public int FeedCount { get; set; } = 0;
    public int AffinityXp { get; set; } = 0;

    private static readonly string ConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GeminiNekoPet");
    private static readonly string ConfigPath = Path.Combine(ConfigDir, "config.json");
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly object _saveLock = new();
    private System.Threading.Timer? _debounceTimer;

    public static PetConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<PetConfig>(json);
                if (cfg != null)
                {
                    cfg.Normalize();
                    return cfg;
                }
            }
        }
        catch { }
        return new PetConfig();
    }

    public void Normalize()
    {
        Scale = Math.Clamp(Scale, 0.5, 2.0);
        BubbleScale = Math.Clamp(BubbleScale, 0.75, 1.5);
        BubbleStaySec = Math.Clamp(BubbleStaySec, 4, 25);
        SpeakIntervalPreset = Math.Clamp(SpeakIntervalPreset, 0, 5);
        if (string.IsNullOrWhiteSpace(Skin)) Skin = "purple";
        if (string.IsNullOrWhiteSpace(WeatherCity)) WeatherCity = "Beijing";
        if (LlmMode != "offline" && LlmMode != "openai" && LlmMode != "gemini") LlmMode = "offline";
        if (PatCount < 0) PatCount = 0;
        if (FeedCount < 0) FeedCount = 0;
        if (AffinityXp < 0) AffinityXp = 0;
    }

    public void Save()
    {
        lock (_saveLock)
        {
            _debounceTimer?.Change(System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);
            WriteConfigCore();
        }
    }

    /// <summary>
    /// Debounced async save: coalesces rapid clicks/drags into a single background disk write (0ms UI blocking).
    /// </summary>
    public void SaveDebounced(int delayMs = 1500)
    {
        lock (_saveLock)
        {
            _debounceTimer ??= new System.Threading.Timer(_ =>
            {
                lock (_saveLock)
                {
                    WriteConfigCore();
                }
            });
            _debounceTimer.Change(delayMs, System.Threading.Timeout.Infinite);
        }
    }

    private void WriteConfigCore()
    {
        try
        {
            Normalize();
            Directory.CreateDirectory(ConfigDir);
            var json = JsonSerializer.Serialize(this, JsonOpts);
            File.WriteAllText(ConfigPath, json);
        }
        catch { }
    }

    public (int MinSec, int MaxSec) GetSpeakIntervalRangeSeconds() => SpeakIntervalPreset switch
    {
        1 => (120, 180),
        2 => (240, 360),
        3 => (480, 720),
        4 => (900, 1200),
        5 => (1200, 1800),
        _ => (0, 0)
    };

    public (int Level, string Badge, string Title, int? NextXp, int Pct) GetAffinityInfo()
    {
        var levels = new (int Lv, int MinXp, string Badge, string Title)[]
        {
            (1, 0, "🌱", "初见哈基米"),
            (2, 30, "🐾", "混熟猫娘"),
            (3, 100, "🎀", "粘人小猫"),
            (4, 250, "💻", "星语代码搭子"),
            (5, 500, "🌟", "双子座贴心伙伴"),
            (6, 1000, "💜", "灵魂羁绊猫娘"),
            (7, 2000, "👑", "永恒本命星猫")
        };

        var cur = levels[0];
        (int Lv, int MinXp, string Badge, string Title)? next = levels[1];
        for (int i = 0; i < levels.Length; i++)
        {
            if (AffinityXp >= levels[i].MinXp)
            {
                cur = levels[i];
                next = i + 1 < levels.Length ? levels[i + 1] : null;
            }
        }

        int pct = next.HasValue
            ? Math.Clamp((int)Math.Round((AffinityXp - cur.MinXp) * 100.0 / Math.Max(1, next.Value.MinXp - cur.MinXp)), 0, 100)
            : 100;
        return (cur.Lv, cur.Badge, cur.Title, next?.MinXp, pct);
    }
}
