using System;
using System.Windows;
using System.Windows.Controls;
using GeminiNekoPet.Models;
using GeminiNekoPet.Services;

namespace GeminiNekoPet;

public partial class SettingsWindow : Window
{
    private readonly PetConfig _config;

    public SettingsWindow(PetConfig config)
    {
        InitializeComponent();
        _config = config;

        ScaleSlider.Value = _config.Scale;
        BubbleScaleSlider.Value = _config.BubbleScale;
        StaySlider.Value = _config.BubbleStaySec;
        SpeakPresetBox.SelectedIndex = _config.SpeakIntervalPreset;
        CityBox.Text = _config.WeatherCity;
        SoundCheck.IsChecked = _config.SoundEnabled;
        AutoWalkCheck.IsChecked = _config.EnableAutoWalk;
        MoodFxCheck.IsChecked = _config.MoodEffectsEnabled;
        FullscreenCheck.IsChecked = _config.HideOnFullscreen;
        BatteryCheck.IsChecked = _config.PauseOnBattery;

        LlmModeBox.SelectedIndex = _config.LlmMode switch
        {
            "openai" => 1,
            "gemini" => 2,
            _ => 0
        };
        EndpointBox.Text = _config.LlmEndpoint;
        ModelBox.Text = _config.LlmModel;
        ApiKeyBox.Password = _config.LlmApiKey;
        UpdateLabels();
    }

    private void UpdateLabels()
    {
        if (ScaleLabel != null) ScaleLabel.Text = $"{Math.Round(ScaleSlider.Value * 100)}%";
        if (BubbleScaleLabel != null) BubbleScaleLabel.Text = $"{Math.Round(BubbleScaleSlider.Value * 100)}%";
        if (StayLabel != null) StayLabel.Text = $"{Math.Round(StaySlider.Value)} 秒";
    }

    private void ScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateLabels();
    private void BubbleScaleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateLabels();
    private void StaySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateLabels();

    private async void TestApi_Click(object sender, RoutedEventArgs e)
    {
        TestApiBtn.IsEnabled = false;
        TestApiStatus.Text = "正在测试连接…";
        try
        {
            var modeItem = LlmModeBox.SelectedItem as ComboBoxItem;
            var probe = new PetConfig
            {
                LlmMode = modeItem?.Tag?.ToString() ?? "offline",
                LlmEndpoint = EndpointBox.Text.Trim(),
                LlmModel = ModelBox.Text.Trim(),
                LlmApiKey = ApiKeyBox.Password.Trim()
            };
            var engine = new GeminiPersonaEngine();
            var (ok, detail) = await engine.TestConnectionAsync(probe);
            TestApiStatus.Foreground = ok
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 231, 183))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(252, 165, 165));
            TestApiStatus.Text = (ok ? "✅ " : "❌ ") + detail;
        }
        finally
        {
            TestApiBtn.IsEnabled = true;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _config.Scale = Math.Round(ScaleSlider.Value, 2);
        _config.BubbleScale = Math.Round(BubbleScaleSlider.Value, 2);
        _config.BubbleStaySec = (int)Math.Round(StaySlider.Value);
        _config.SpeakIntervalPreset = Math.Max(0, SpeakPresetBox.SelectedIndex);
        _config.WeatherCity = string.IsNullOrWhiteSpace(CityBox.Text) ? "Beijing" : CityBox.Text.Trim();
        _config.SoundEnabled = SoundCheck.IsChecked == true;
        _config.EnableAutoWalk = AutoWalkCheck.IsChecked == true;
        _config.MoodEffectsEnabled = MoodFxCheck.IsChecked == true;
        _config.HideOnFullscreen = FullscreenCheck.IsChecked == true;
        _config.PauseOnBattery = BatteryCheck.IsChecked == true;

        var modeItem = LlmModeBox.SelectedItem as ComboBoxItem;
        _config.LlmMode = modeItem?.Tag?.ToString() ?? "offline";
        _config.LlmEndpoint = EndpointBox.Text.Trim();
        _config.LlmModel = ModelBox.Text.Trim();
        _config.LlmApiKey = ApiKeyBox.Password.Trim();
        _config.Save();

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
