using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Media;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MenuItem = System.Windows.Controls.MenuItem;
using GeminiNekoPet.Models;
using GeminiNekoPet.Services;

namespace GeminiNekoPet;

public partial class MainWindow : Window
{
    private readonly PetConfig _config;
    private readonly GeminiPersonaEngine _persona = new();
    private readonly AnimationManager _animManager = new();
    private readonly Dictionary<string, SoundPlayer> _soundPlayers = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _assetsDir;
    private readonly Random _rng = new();

    private NotifyIcon? _trayIcon;
    private readonly DispatcherTimer _typewriterTimer;
    private readonly DispatcherTimer _bubbleHideTimer;
    private readonly DispatcherTimer _poseResetTimer;
    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _speakTimer;
    private readonly DispatcherTimer _behaviorTimer;
    private readonly DispatcherTimer _walkTimer;
    private readonly DispatcherTimer _dragTiltResetTimer;
    private readonly Stopwatch _walkClock = new();

    private string _fullBubbleText = "";
    private int _typeIndex = 0;
    private bool _bubbleHovered = false;
    private string _currentPose = "idle";

    // DPI-exact 1:1 dragging state
    private bool _isDragging = false;
    private bool _dragMoved = false;
    private bool _dragReacted = false;
    private System.Windows.Point _dragStartCursorDip;
    private double _lastDragCursorX;
    private double _dragStartLeft;
    private double _dragStartTop;

    // Smooth deceleration & stride-aligned walking state
    private bool _isWalking = false;
    private bool _walkFinishingStride = false;
    private double _walkTargetX = 0;
    private double _walkSpeedPxPerSec = 72.0;
    private double _lastWalkSec = 0;

    // Rapid-click & sound throttling
    private int _pokeCombo = 0;
    private DateTime _lastPokeAt = DateTime.MinValue;
    private DateTime _lastPoseSwitchAt = DateTime.MinValue;
    private DateTime _lastSoundAt = DateTime.MinValue;
    private DateTime _nextAutoSpeakAt = DateTime.MaxValue;
    private WeatherSnapshot? _weather;
    private bool _isClosing = false;
    private bool _hiddenByFullscreen = false;
    private int _fullscreenHitStreak = 0;

    public MainWindow()
    {
        InitializeComponent();
        _config = PetConfig.Load();
        _assetsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets");

        _typewriterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
        _typewriterTimer.Tick += TypewriterTimer_Tick;

        _bubbleHideTimer = new DispatcherTimer();
        _bubbleHideTimer.Tick += (_, _) =>
        {
            _bubbleHideTimer.Stop();
            if (!_bubbleHovered) HideBubble();
        };

        _poseResetTimer = new DispatcherTimer();
        _poseResetTimer.Tick += (_, _) =>
        {
            _poseResetTimer.Stop();
            if (!_isWalking && !_isDragging && _currentPose != "idle")
                SetPose("idle");
        };

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _pollTimer.Tick += PollTimer_Tick;

        _speakTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _speakTimer.Tick += SpeakTimer_Tick;

        _behaviorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(18) };
        _behaviorTimer.Tick += BehaviorTimer_Tick;

        _walkTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(20) };
        _walkTimer.Tick += WalkTimer_Tick;

        _dragTiltResetTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        _dragTiltResetTimer.Tick += (_, _) =>
        {
            _dragTiltResetTimer.Stop();
            if (_isDragging && Math.Abs(AvatarRotateTransform.Angle) > 0.2)
            {
                var settle = new DoubleAnimation(AvatarRotateTransform.Angle, 0.0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                Timeline.SetDesiredFrameRate(settle, 24);
                AvatarRotateTransform.BeginAnimation(RotateTransform.AngleProperty, settle);
            }
        };

        // Return cleanly to idle on the exact final frame of non-looping Veo clips (zero pause / zero early cut!)
        AnimPlayer.NonLoopClipCompleted += completedAction =>
        {
            if (_isClosing || _isWalking || _isDragging) return;
            if (string.Equals(_currentPose, completedAction, StringComparison.OrdinalIgnoreCase))
            {
                _poseResetTimer.Stop();
                SetPose("idle");
            }
        };
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        // Set DPI x Scale native HD decode resolution BEFORE ReloadAll so startup preloads once at exact crispness!
        var dpi = VisualTreeHelper.GetDpi(this);
        int targetW = ComputeTargetDecodeWidth(_config.Scale, dpi.DpiScaleX);
        _animManager.SetTargetResolution(targetW);
        _animManager.ReloadAll();
        AnimPlayer.BindManager(_animManager);
        ApplyVisualConfig();
        RestoreWindowPosition();
        InitTrayIcon();
        SetPose("idle");

        // Preload tiny WAV files into memory once in background (0 disk I/O during clicks)
        _ = Task.Run(PreloadSounds);

        _pollTimer.Start();
        _speakTimer.Start();
        _behaviorTimer.Start();
        ScheduleNextAutoSpeak(initialDelaySec: 45);

        // Background weather fetch
        _ = Task.Run(async () =>
        {
            _weather = await WeatherAndNewsService.GetWeatherAsync(_config.WeatherCity);
        });

        // Startup curtsy greeting (plays full silky Veo curtsy bow and returns cleanly via NonLoopClipCompleted!)
        await Task.Delay(420);
        if (_isClosing) return;
        var greet = _persona.GetStartupGreeting(_config);
        PlaySound("combo_chime");
        SetPose("bow", 8500);
        ShowBubble(greet.Text);
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        AnimPlayer.StopLoop();
        _animManager.Dispose();
        lock (_soundPlayers)
        {
            foreach (var sp in _soundPlayers.Values)
            {
                try { sp.Dispose(); } catch { }
            }
            _soundPlayers.Clear();
        }
        _config.WindowLeft = Left;
        _config.WindowTop = Top;
        _config.Save();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }

    private void PreloadSounds()
    {
        try
        {
            string soundDir = Path.Combine(_assetsDir, "sounds");
            if (!Directory.Exists(soundDir)) return;
            foreach (var file in Directory.GetFiles(soundDir, "*.wav"))
            {
                string key = Path.GetFileNameWithoutExtension(file);
                try
                {
                    var sp = new SoundPlayer(file);
                    sp.Load(); // Preload into SoundPlayer's native memory buffer once (0 disk/alloc on Play!)
                    lock (_soundPlayers)
                    {
                        _soundPlayers[key] = sp;
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private void RestoreWindowPosition()
    {
        var wa = SystemParameters.WorkArea;
        if (_config.WindowLeft >= 0 && _config.WindowTop >= 0 &&
            _config.WindowLeft < wa.Right - 40 && _config.WindowTop < wa.Bottom - 40)
        {
            Left = _config.WindowLeft;
            Top = _config.WindowTop;
        }
        else
        {
            Left = wa.Right - Width - 16;
            Top = wa.Bottom - Height;
        }
        UpdateHorizontalFlip();
    }

    private void UpdateHorizontalFlip()
    {
        var wa = SystemParameters.WorkArea;
        double centerX = Left + Width / 2.0;
        AvatarFlipTransform.ScaleX = centerX < (wa.Left + wa.Width * 0.35) ? -1 : 1;
    }

    private static int ComputeTargetDecodeWidth(double scale, double dpiScale)
    {
        // 1.15x gentle supersampling -> razor-sharp Fant downsampling from 480x518 HD even at 180% zoom!
        return Math.Clamp((int)Math.Round(224.0 * scale * Math.Max(1.0, dpiScale) * 1.15), 336, 480);
    }

    private void ApplyVisualConfig()
    {
        double stageW = Math.Round(224.0 * _config.Scale);
        double stageH = Math.Round(242.0 * _config.Scale);
        PetStage.Width = stageW;
        PetStage.Height = stageH;
        AnimPlayer.Width = stageW;
        AnimPlayer.Height = stageH;

        BubbleScaleTransform.ScaleX = _config.BubbleScale;
        BubbleScaleTransform.ScaleY = _config.BubbleScale;
        Width = Math.Max(310, Math.Round(240 * _config.Scale) + 90);
        Height = Math.Max(390, stageH + Math.Round(160 * _config.BubbleScale));

        if (IsLoaded)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            int targetW = ComputeTargetDecodeWidth(_config.Scale, dpi.DpiScaleX);
            bool resized = _animManager.SetTargetResolution(targetW);
            AnimPlayer.SyncCanvasResolution(_config.Scale);
            if (resized && !_isWalking && !_isDragging)
                AnimPlayer.SetAction(_currentPose, forceReload: true);
        }
        else
        {
            AnimPlayer.SyncCanvasResolution(_config.Scale);
        }
        UpdateMoodFx(_currentPose);
    }

    private void SetThinkingSpinner(bool active)
    {
        if (active)
        {
            ThinkingRing.Visibility = Visibility.Visible;
            var spinAnim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.0))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            Timeline.SetDesiredFrameRate(spinAnim, 24);
            SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, spinAnim);
        }
        else
        {
            SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            SpinnerRotate.Angle = 0;
            ThinkingRing.Visibility = Visibility.Collapsed;
        }
    }

    private void SetPose(string pose, int holdMs = 0)
    {
        _currentPose = pose;
        AnimPlayer.SetAction(pose);
        UpdateMoodFx(pose);

        // Metadata-only lookup (0ms, never triggers synchronous PNG decoding on UI thread!)
        var clip = _animManager.ResolveClip(pose);
        if (holdMs > 0 && clip != null && !clip.Loop && clip.HasMultiFrame)
        {
            // Safety fallback timeout slightly above clip duration; normal return happens frame-accurately via NonLoopClipCompleted!
            holdMs = Math.Max(holdMs, clip.DurationMs + 800);
        }

        if (holdMs > 0)
        {
            _poseResetTimer.Stop();
            _poseResetTimer.Interval = TimeSpan.FromMilliseconds(holdMs);
            _poseResetTimer.Start();
        }
        else
        {
            _poseResetTimer.Stop();
        }
    }

    private void UpdateMoodFx(string pose)
    {
        if (!_config.MoodEffectsEnabled)
        {
            MoodFxText.Text = "";
            MoodFxTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            MoodFxTranslate.Y = 0;
            return;
        }

        MoodFxText.Text = pose switch
        {
            "sleep" or "sleepy" => "Zzz",
            "angry" => "💢",
            "shy" or "heart" => "💕",
            "sparkle" or "celebrate" or "wave" => "✨",
            "dizzy" => "💫",
            "sweat" => "💧",
            "think" => "💭",
            "coding" => "⚡",
            "read" => "📖",
            "drink" => "☕",
            _ => ""
        };
        MoodFxText.Foreground = pose switch
        {
            "sleep" or "sleepy" => new SolidColorBrush(System.Windows.Media.Color.FromRgb(129, 140, 248)),
            "sparkle" or "celebrate" => new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 191, 36)),
            _ => System.Windows.Media.Brushes.White
        };

        if (!string.IsNullOrEmpty(MoodFxText.Text))
        {
            var bob = new DoubleAnimation(0, -6, TimeSpan.FromSeconds(0.85))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Timeline.SetDesiredFrameRate(bob, 20);
            MoodFxTranslate.BeginAnimation(TranslateTransform.YProperty, bob);
        }
        else
        {
            MoodFxTranslate.BeginAnimation(TranslateTransform.YProperty, null);
            MoodFxTranslate.Y = 0;
        }
    }

    private void PlaySquashBounce()
    {
        var sx = new DoubleAnimation(1.08, 1.0, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new ElasticEase { Oscillations = 1, Springiness = 4 }
        };
        var sy = new DoubleAnimation(0.88, 1.0, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new ElasticEase { Oscillations = 1, Springiness = 4 }
        };
        Timeline.SetDesiredFrameRate(sx, 24);
        Timeline.SetDesiredFrameRate(sy, 24);
        AvatarSquashTransform.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        AvatarSquashTransform.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
    }

    private void PlaySound(string soundKey)
    {
        if (!_config.SoundEnabled) return;
        var now = DateTime.UtcNow;
        if ((now - _lastSoundAt).TotalMilliseconds < 90) return;
        _lastSoundAt = now;

        SoundPlayer? sp;
        lock (_soundPlayers)
        {
            _soundPlayers.TryGetValue(soundKey, out sp);
        }
        if (sp == null) return;

        try
        {
            sp.Play();
        }
        catch { }
    }

    private void ShowBubble(string text)
    {
        _typewriterTimer.Stop();
        _bubbleHideTimer.Stop();
        _fullBubbleText = text;
        _typeIndex = 0;
        BubbleText.Text = "";
        BubbleContainer.Visibility = Visibility.Visible;
        var fadeIn = new DoubleAnimation(BubbleContainer.Opacity, 1.0, TimeSpan.FromMilliseconds(180));
        Timeline.SetDesiredFrameRate(fadeIn, 24);
        BubbleContainer.BeginAnimation(OpacityProperty, fadeIn);
        _typewriterTimer.Start();
    }

    private void TypewriterTimer_Tick(object? sender, EventArgs e)
    {
        if (_typeIndex >= _fullBubbleText.Length)
        {
            _typewriterTimer.Stop();
            ScheduleBubbleHide();
            return;
        }
        int step = _fullBubbleText.Length > 40 ? 2 : 1;
        _typeIndex = Math.Min(_fullBubbleText.Length, _typeIndex + step);
        BubbleText.Text = _fullBubbleText[.._typeIndex];
    }

    private void ScheduleBubbleHide()
    {
        if (_bubbleHovered) return;
        _bubbleHideTimer.Stop();
        _bubbleHideTimer.Interval = TimeSpan.FromSeconds(_config.BubbleStaySec);
        _bubbleHideTimer.Start();
    }

    private void HideBubble()
    {
        _typewriterTimer.Stop();
        _bubbleHideTimer.Stop();
        var fadeOut = new DoubleAnimation(BubbleContainer.Opacity, 0.0, TimeSpan.FromMilliseconds(180));
        Timeline.SetDesiredFrameRate(fadeOut, 24);
        fadeOut.Completed += (_, _) =>
        {
            if (BubbleContainer.Opacity < 0.05)
                BubbleContainer.Visibility = Visibility.Collapsed;
        };
        BubbleContainer.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void Bubble_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_typeIndex < _fullBubbleText.Length)
        {
            _typewriterTimer.Stop();
            _typeIndex = _fullBubbleText.Length;
            BubbleText.Text = _fullBubbleText;
            ScheduleBubbleHide();
        }
        else
        {
            HideBubble();
        }
    }

    private void Bubble_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _bubbleHovered = true;
        _bubbleHideTimer.Stop();
    }

    private void Bubble_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _bubbleHovered = false;
        if (BubbleContainer.Visibility == Visibility.Visible && _typeIndex >= _fullBubbleText.Length)
            ScheduleBubbleHide();
    }

    // ---- DPI-Exact 1:1 Dragging & Zero-Lag Poking ----
    private System.Windows.Point GetCursorDipPosition()
    {
        var (px, py) = SystemAwarenessService.GetCursorScreenPoint();
        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
        return new System.Windows.Point(px / sx, py / sy);
    }

    private void Pet_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        StopWalking(resetToIdle: false);
        _isDragging = true;
        _dragMoved = false;
        _dragReacted = false;
        _dragStartCursorDip = GetCursorDipPosition();
        _lastDragCursorX = _dragStartCursorDip.X;
        _dragStartLeft = Left;
        _dragStartTop = Top;
        PetStage.CaptureMouse();
        AvatarSquashTransform.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        AvatarSquashTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        AvatarSquashTransform.ScaleX = 1.05;
        AvatarSquashTransform.ScaleY = 0.90;
        PlaySound("boing_press");
    }

    private void Pet_MouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging) return;
        var cur = GetCursorDipPosition();
        double dx = cur.X - _dragStartCursorDip.X;
        double dy = cur.Y - _dragStartCursorDip.Y;
        if (_dragMoved || Math.Abs(dx) > 4 || Math.Abs(dy) > 4)
        {
            _dragMoved = true;
            Left = _dragStartLeft + dx;
            Top = _dragStartTop + dy;

            // Gentle velocity-based tilt (sways with movement, springs back smoothly to 0° when mouse pauses)
            double vx = cur.X - _lastDragCursorX;
            _lastDragCursorX = cur.X;
            AvatarRotateTransform.BeginAnimation(RotateTransform.AngleProperty, null);
            double targetAngle = Math.Clamp(vx * 0.85, -11, 11);
            AvatarRotateTransform.Angle = AvatarRotateTransform.Angle * 0.72 + targetAngle * 0.28;
            _dragTiltResetTimer.Stop();
            _dragTiltResetTimer.Start();

            if (_currentPose != "lifted") SetPose("lifted");
            if (!_dragReacted && (Math.Abs(dx) > 45 || Math.Abs(dy) > 45))
            {
                _dragReacted = true;
                var lift = _persona.GetDragLiftReaction();
                ShowBubble(lift.Text);
            }
        }
    }

    private void Pet_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        _dragTiltResetTimer.Stop();
        PetStage.ReleaseMouseCapture();
        AvatarRotateTransform.BeginAnimation(RotateTransform.AngleProperty, null);
        AvatarRotateTransform.Angle = 0;
        PlaySquashBounce();

        if (_dragMoved)
        {
            SetPose("idle");
            UpdateHorizontalFlip();
            _config.WindowLeft = Left;
            _config.WindowTop = Top;
            _config.SaveDebounced();
            return;
        }

        // Single / Combo Poke (0ms UI blocking, debounced save & async cancelable pose switch!)
        var now = DateTime.Now;
        _pokeCombo = (now - _lastPokeAt).TotalMilliseconds <= 1700 ? _pokeCombo + 1 : 1;
        _lastPokeAt = now;

        _config.PatCount++;
        int xpGain = (_pokeCombo == 3 || _pokeCombo == 5 || _pokeCombo >= 7) ? 4 : 2;
        int prevLv = _config.GetAffinityInfo().Level;
        _config.AffinityXp += xpGain;
        int nextLv = _config.GetAffinityInfo().Level;
        _config.SaveDebounced();

        if (nextLv > prevLv)
        {
            var aff = _config.GetAffinityInfo();
            PlaySound("combo_chime");
            _lastPoseSwitchAt = now;
            SetPose("heart", 8000);
            ShowBubble($"🎉 好感度升到 Lv.{aff.Level}「{aff.Badge} {aff.Title}」啦！送你一颗大爱心喵 💖");
            return;
        }

        bool isMilestone = _pokeCombo is 1 or 3 or 5 or >= 7;
        var reaction = _persona.GetPokeReaction(_pokeCombo, _config);
        if (_pokeCombo >= 7) _pokeCombo = 0;
        PlaySound(xpGain > 2 ? "combo_chime" : "boing_release");
        ShowBubble(reaction.Text);

        // During rapid spam-clicks (<260ms apart on non-milestone combos), let current squash+animation flow smoothly
        // without restarting frame 0 every 100ms; milestone combos (1/3/5/7) ALWAYS trigger immediately!
        if (isMilestone || (now - _lastPoseSwitchAt).TotalMilliseconds >= 260)
        {
            _lastPoseSwitchAt = now;
            string pokePose = reaction.SuggestedPose == "sparkle" && _pokeCombo == 1
                ? (_rng.Next(2) == 0 ? "wave" : "celebrate")
                : reaction.SuggestedPose;
            SetPose(pokePose, 3200);
        }
    }

    // ---- Autonomous Chibi Actions & Smooth Stride-Aligned Walking ----
    private void BehaviorTimer_Tick(object? sender, EventArgs e)
    {
        if (_isClosing || _hiddenByFullscreen || _isDragging || _isWalking) return;
        if (!_config.EnableAutoWalk) return;
        if (_currentPose != "idle") return;

        _behaviorTimer.Interval = TimeSpan.FromSeconds(_rng.Next(14, 29));

        int hour = DateTime.Now.Hour;
        double r = _rng.NextDouble();
        if ((hour >= 23 || hour < 5) && r < 0.42)
        {
            SetPose("sleep", 8500);
            return;
        }

        if (r < 0.26 && _animManager.HasDedicatedMultiFrame("walk"))
        {
            StartAutonomousWalk();
        }
        else
        {
            string[] pool = { "think", "stretch", "drink", "read", "coding", "heart", "wave", "xd", "shy", "eat" };
            SetPose(pool[_rng.Next(pool.Length)], 8000);
        }
    }

    private void StartAutonomousWalk()
    {
        var wa = SystemParameters.WorkArea;
        double minX = wa.Left + 24;
        double maxX = Math.Max(minX + 40, wa.Right - Width - 24);
        double delta = (_rng.Next(2) == 0 ? 1 : -1) * _rng.Next(120, 320);
        double target = Math.Clamp(Left + delta, minX, maxX);
        if (Math.Abs(target - Left) < 55)
            target = Left > (minX + maxX) / 2 ? Math.Max(minX, Left - 200) : Math.Min(maxX, Left + 200);

        _walkTargetX = target;
        _walkSpeedPxPerSec = 66.0 + _rng.NextDouble() * 18.0; // Matches 22fps stride naturally (~70-84 px/s)
        _isWalking = true;
        _walkFinishingStride = false;
        AnimPlayer.CancelStopAtCycleBoundary();

        // Walk frames naturally face 3/4 left; flip horizontally when walking right
        AvatarFlipTransform.ScaleX = _walkTargetX < Left ? 1 : -1;
        SetPose("walk");

        _walkClock.Restart();
        _lastWalkSec = 0;
        _walkTimer.Start();
    }

    private void WalkTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isWalking || _isDragging || _isClosing)
        {
            StopWalking(resetToIdle: !_isDragging);
            return;
        }

        double now = _walkClock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastWalkSec, 0.004, 0.06);
        _lastWalkSec = now;

        double diff = _walkTargetX - Left;
        double absDiff = Math.Abs(diff);

        // Once inside the final ~38px braking zone, arm stride-boundary stop WHILE still gliding forward
        // so she never walks in place AND always plants her feet neatly on walk/001.png before switching to idle!
        if (absDiff <= 38.0 && !_walkFinishingStride)
        {
            _walkFinishingStride = true;
            AnimPlayer.RequestStopAtCycleBoundary(() =>
            {
                if (_isClosing || _isDragging || !_isWalking) return;
                _isWalking = false;
                _walkFinishingStride = false;
                _walkTimer.Stop();
                SetPose("idle");
                _config.WindowLeft = Left;
                _config.WindowTop = Top;
                _config.SaveDebounced();
            });
        }

        if (absDiff <= 1.2)
        {
            Left = _walkTargetX;
            // Safety cap: if already right at target, finish smoothly right away
            _isWalking = false;
            _walkFinishingStride = false;
            _walkTimer.Stop();
            AnimPlayer.CancelStopAtCycleBoundary();
            SetPose("idle");
            _config.WindowLeft = Left;
            _config.WindowTop = Top;
            _config.SaveDebounced();
            return;
        }

        // Gentle ease-out deceleration over the final 42px so stopping feels natural, never abrupt
        double ease = absDiff < 42.0 ? Math.Clamp(absDiff / 42.0, 0.40, 1.0) : 1.0;
        double step = Math.Min(absDiff, _walkSpeedPxPerSec * ease * dt);
        Left += Math.Sign(diff) * step;
    }

    private void StopWalking(bool resetToIdle = true)
    {
        _isWalking = false;
        _walkFinishingStride = false;
        _walkTimer.Stop();
        AnimPlayer.CancelStopAtCycleBoundary();
        if (resetToIdle && _currentPose == "walk") SetPose("idle");
    }

    // ---- Background Polling (Fullscreen auto-hide + Auto spontaneous speech) ----
    private void PollTimer_Tick(object? sender, EventArgs e)
    {
        if (_isClosing) return;

        if (_config.HideOnFullscreen)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            bool fs = SystemAwarenessService.IsFullscreenAppRunning(hwnd);
            if (fs)
            {
                _fullscreenHitStreak++;
                // Require 2 consecutive checks before hiding to eliminate transient Alt+Tab / popup flickers
                if (!_hiddenByFullscreen && _fullscreenHitStreak >= 2)
                {
                    _hiddenByFullscreen = true;
                    StopWalking(resetToIdle: true);
                    AnimPlayer.StopLoop();
                    Hide();
                }
            }
            else
            {
                _fullscreenHitStreak = 0;
                if (_hiddenByFullscreen)
                {
                    _hiddenByFullscreen = false;
                    Show();
                    SystemAwarenessService.EnsureTopmostNoActivate(hwnd);
                    AnimPlayer.StartLoop();
                }
            }
        }
        else if (_hiddenByFullscreen)
        {
            _fullscreenHitStreak = 0;
            _hiddenByFullscreen = false;
            Show();
            SystemAwarenessService.EnsureTopmostNoActivate(new WindowInteropHelper(this).Handle);
            AnimPlayer.StartLoop();
        }
    }

    private void ScheduleNextAutoSpeak(int? initialDelaySec = null)
    {
        var (minS, maxS) = _config.GetSpeakIntervalRangeSeconds();
        if (minS <= 0)
        {
            _nextAutoSpeakAt = DateTime.MaxValue;
            return;
        }
        int delay = initialDelaySec ?? _rng.Next(minS, maxS + 1);
        _nextAutoSpeakAt = DateTime.Now.AddSeconds(delay);
    }

    private async void SpeakTimer_Tick(object? sender, EventArgs e)
    {
        if (_isClosing || _hiddenByFullscreen || DateTime.Now < _nextAutoSpeakAt) return;
        if (SystemAwarenessService.GetIdleMilliseconds() < 2500) return;

        ScheduleNextAutoSpeak();
        await TriggerSpontaneousSpeechAsync();
    }

    private async Task TriggerSpontaneousSpeechAsync()
    {
        SetThinkingSpinner(true);
        try
        {
            var win = await Task.Run(SystemAwarenessService.GetActiveWindowContext);
            var utterance = await _persona.GenerateContextualSpeechAsync(_config, win, _weather);
            SetThinkingSpinner(false);
            if (!_isWalking && !_isDragging)
                SetPose(utterance.SuggestedPose, 4000);
            ShowBubble(utterance.Text);
        }
        catch
        {
            SetThinkingSpinner(false);
        }
    }

    // ---- Context Menu & System Tray ----
    private void Pet_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var menu = BuildWpfContextMenu();
        menu.IsOpen = true;
    }

    private System.Windows.Controls.ContextMenu BuildWpfContextMenu()
    {
        var aff = _config.GetAffinityInfo();
        var menu = new System.Windows.Controls.ContextMenu();

        var header = new MenuItem { Header = $"✦ Gemini娘 · {aff.Badge} Lv.{aff.Level} {aff.Title} ({aff.Pct}%)", IsEnabled = false };
        menu.Items.Add(header);
        menu.Items.Add(new Separator());

        var speakNow = new MenuItem { Header = "💬 吐字测试（立刻说一句）" };
        speakNow.Click += async (_, _) => await TriggerSpontaneousSpeechAsync();
        menu.Items.Add(speakNow);

        var chatItem = new MenuItem { Header = "🤖 和 Gemini 娘聊天" };
        chatItem.Click += (_, _) => OpenChatWindow();
        menu.Items.Add(chatItem);

        var feedItem = new MenuItem { Header = $"🐟 喂小鱼干（已喂 {_config.FeedCount} 条）" };
        feedItem.Click += (_, _) => FeedNeko();
        menu.Items.Add(feedItem);

        menu.Items.Add(new Separator());

        var weatherItem = new MenuItem { Header = $"🌤 播报天气（{_config.WeatherCity}）" };
        weatherItem.Click += async (_, _) => await SpeakWeatherAsync();
        menu.Items.Add(weatherItem);

        var newsItem = new MenuItem { Header = "📰 科技新闻速递" };
        newsItem.Click += async (_, _) => await SpeakNewsAsync();
        menu.Items.Add(newsItem);

        menu.Items.Add(new Separator());

        // Action & Expression playground submenu
        var exprMenu = new MenuItem { Header = "💃 动作与表情表演" };
        var walkNow = new MenuItem { Header = "🚶 桌面散步一圈" };
        walkNow.Click += (_, _) =>
        {
            StartAutonomousWalk();
            ShowBubble(_persona.GetMenuActionLine("walk"));
        };
        exprMenu.Items.Add(walkNow);
        exprMenu.Items.Add(new Separator());

        var exprs = new (string Key, string Label)[]
        {
            ("wave", "👋 元气挥手"),
            ("bow", "🙇 优雅行礼"),
            ("heart", "💖 双手比心"),
            ("eat", "🐟 现场吃小鱼干"),
            ("drink", "🍵 捧杯喝茶"),
            ("read", "📖 翻看小本本"),
            ("coding", "💻 一起敲代码"),
            ("xd", "😆 歪头开心笑"),
            ("celebrate", "✨ 开心跳跃"),
            ("shy", "🥰 害羞捂脸"),
            ("angry", "💢 气鼓鼓叉腰"),
            ("sleep", "💤 坐下打盹"),
            ("think", "🤔 托腮思考"),
            ("stretch", "🙆 伸个懒腰"),
            ("dizzy", "💫 被戳晕")
        };
        foreach (var (k, lbl) in exprs)
        {
            var ei = new MenuItem { Header = lbl };
            string pk = k;
            ei.Click += (_, _) =>
            {
                StopWalking(resetToIdle: false);
                PlaySound("boing_release");
                SetPose(pk, 4800);
                ShowBubble(_persona.GetMenuActionLine(pk));
            };
            exprMenu.Items.Add(ei);
        }
        menu.Items.Add(exprMenu);

        var autoWalkToggle = new MenuItem { Header = "🐾 自主散步与随机动作", IsChecked = _config.EnableAutoWalk };
        autoWalkToggle.Click += (_, _) =>
        {
            _config.EnableAutoWalk = !_config.EnableAutoWalk;
            _config.SaveDebounced();
            if (!_config.EnableAutoWalk) StopWalking();
            ShowBubble(_config.EnableAutoWalk ? "耶！本喵可以在桌面上自由活动啦 🐾" : "好哒，本喵就乖乖待在原地陪主人喵～");
        };
        menu.Items.Add(autoWalkToggle);

        var animMenu = new MenuItem { Header = $"🎬 逐帧动画素材（已载入 {_animManager.GetMultiFrameClipCount()} 套多帧）" };
        var reloadAnim = new MenuItem { Header = "🔄 重载动画帧（免重启热更新）" };
        reloadAnim.Click += (_, _) =>
        {
            _animManager.ReloadAll();
            AnimPlayer.BindManager(_animManager);
            ShowBubble($"已重新载入动画素材！当前共有 {_animManager.GetMultiFrameClipCount()} 套多帧动作可用 ✨");
        };
        animMenu.Items.Add(reloadAnim);

        var openAnimDir = new MenuItem { Header = "📂 打开动画素材目录 (assets/animations)" };
        openAnimDir.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(_animManager.AnimationsDirectory);
                Process.Start(new ProcessStartInfo
                {
                    FileName = _animManager.AnimationsDirectory,
                    UseShellExecute = true
                });
            }
            catch { }
        };
        animMenu.Items.Add(openAnimDir);
        menu.Items.Add(animMenu);

        // Scale submenu
        var scaleMenu = new MenuItem { Header = $"📏 缩放大小 ({Math.Round(_config.Scale * 100)}%)" };
        foreach (double s in new[] { 0.6, 0.8, 1.0, 1.25, 1.5, 1.8 })
        {
            var scItem = new MenuItem { Header = $"{Math.Round(s * 100)}%", IsChecked = Math.Abs(_config.Scale - s) < 0.05 };
            double val = s;
            scItem.Click += (_, _) =>
            {
                _config.Scale = val;
                _config.SaveDebounced();
                ApplyVisualConfig();
            };
            scaleMenu.Items.Add(scItem);
        }
        menu.Items.Add(scaleMenu);

        var settingsItem = new MenuItem { Header = "⚙️ 设置..." };
        settingsItem.Click += (_, _) => OpenSettingsWindow();
        menu.Items.Add(settingsItem);

        menu.Items.Add(new Separator());

        var exitItem = new MenuItem { Header = "🚪 温柔道别并退出" };
        exitItem.Click += async (_, _) => await GracefulExitAsync();
        menu.Items.Add(exitItem);

        return menu;
    }

    private void FeedNeko()
    {
        StopWalking(resetToIdle: false);
        _config.FeedCount++;
        int prevLv = _config.GetAffinityInfo().Level;
        _config.AffinityXp += 10;
        int nextLv = _config.GetAffinityInfo().Level;
        _config.SaveDebounced();

        PlaySound("combo_chime");
        PlaySquashBounce();

        if (nextLv > prevLv)
        {
            var aff = _config.GetAffinityInfo();
            SetPose("eat", 7800);
            ShowBubble($"🎉 吃完鲷鱼烧升到 Lv.{aff.Level}「{aff.Badge} {aff.Title}」啦！最喜欢主人 ♥");
        }
        else
        {
            var r = _persona.GetFeedReaction(_config);
            SetPose("eat", 7800);
            ShowBubble(r.Text);
        }
    }

    private async Task SpeakWeatherAsync()
    {
        SetThinkingSpinner(true);
        try
        {
            _weather = await WeatherAndNewsService.GetWeatherAsync(_config.WeatherCity, forceRefresh: true);
            SetPose("sparkle", 7800);
            ShowBubble(WeatherAndNewsService.FormatGeminiWeatherReport(_weather));
        }
        finally
        {
            SetThinkingSpinner(false);
        }
    }

    private async Task SpeakNewsAsync()
    {
        SetThinkingSpinner(true);
        try
        {
            string news = await WeatherAndNewsService.GetGeminiTechNewsAsync();
            SetPose("read", 8000);
            ShowBubble(news);
        }
        finally
        {
            SetThinkingSpinner(false);
        }
    }

    private void OpenSettingsWindow()
    {
        var win = new SettingsWindow(_config);
        if (win.ShowDialog() == true)
        {
            ApplyVisualConfig();
            ScheduleNextAutoSpeak();
            ShowBubble("设置已保存！本喵已经焕然一新啦 ✨");
        }
    }

    private void OpenChatWindow()
    {
        var chat = new ChatWindow(_config, _persona, (reply) =>
        {
            SetPose("sparkle", 7800);
            ShowBubble(reply.Length > 60 ? reply[..60] + "…" : reply);
        });
        chat.Show();
    }

    private async Task GracefulExitAsync()
    {
        if (_isClosing) return;
        _isClosing = true;
        StopWalking(resetToIdle: false);
        _pollTimer.Stop();
        _speakTimer.Stop();
        _behaviorTimer.Stop();

        var bye = _persona.GetFarewellMessage();
        PlaySound("nya_release");
        SetPose("bow", 3000);
        ShowBubble(bye.Text);
        await Task.Delay(2100);
        System.Windows.Application.Current.Shutdown();
    }

    private void InitTrayIcon()
    {
        try
        {
            Icon? icon = null;
            string logoPath = Path.Combine(_assetsDir, "logo.png");
            if (File.Exists(logoPath))
            {
                using var bmp = new Bitmap(logoPath);
                icon = System.Drawing.Icon.FromHandle(bmp.GetHicon());
            }

            _trayIcon = new NotifyIcon
            {
                Icon = icon ?? SystemIcons.Application,
                Visible = true,
                Text = "Gemini娘桌宠 (哈基米桌面陪伴)"
            };

            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("💬 吐字测试", null, async (_, _) => await Dispatcher.InvokeAsync(async () => await TriggerSpontaneousSpeechAsync()));
            trayMenu.Items.Add("🤖 和 Gemini 娘聊天", null, (_, _) => Dispatcher.Invoke(OpenChatWindow));
            trayMenu.Items.Add("🌤 播报天气", null, async (_, _) => await Dispatcher.InvokeAsync(async () => await SpeakWeatherAsync()));
            trayMenu.Items.Add("📰 科技新闻", null, async (_, _) => await Dispatcher.InvokeAsync(async () => await SpeakNewsAsync()));
            trayMenu.Items.Add("⚙️ 设置", null, (_, _) => Dispatcher.Invoke(OpenSettingsWindow));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("🚪 退出", null, async (_, _) => await Dispatcher.InvokeAsync(async () => await GracefulExitAsync()));
            _trayIcon.ContextMenuStrip = trayMenu;
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(() =>
            {
                Show();
                AnimPlayer.StartLoop();
                Activate();
            });
        }
        catch { }
    }
}
