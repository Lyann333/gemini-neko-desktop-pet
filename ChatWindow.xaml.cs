using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GeminiNekoPet.Models;
using GeminiNekoPet.Services;

namespace GeminiNekoPet;

public partial class ChatWindow : Window
{
    private readonly PetConfig _config;
    private readonly GeminiPersonaEngine _persona;
    private readonly Action<string> _onReply;

    public ChatWindow(PetConfig config, GeminiPersonaEngine persona, Action<string> onReply)
    {
        InitializeComponent();
        _config = config;
        _persona = persona;
        _onReply = onReply;

        string modeLabel = _config.LlmMode switch
        {
            "gemini" => $"Gemini API ({_config.LlmModel})",
            "openai" => $"本地/OpenAI ({_config.LlmModel})",
            _ => "离线哈基米模式"
        };
        HeaderStatus.Text = $"✦ Gemini 娘聊天室 · {modeLabel}";
        AppendBubble("Gemini 娘", "主人找我聊天啦？有什么想聊的或者遇到啥难题都可以告诉我喵 ✨", isUser: false);
    }

    private void AppendBubble(string sender, string text, bool isUser)
    {
        var border = new Border
        {
            Background = new SolidColorBrush(isUser
                ? System.Windows.Media.Color.FromRgb(79, 70, 229)
                : System.Windows.Media.Color.FromRgb(34, 37, 61)),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 7, 10, 7),
            Margin = isUser ? new Thickness(48, 0, 0, 8) : new Thickness(0, 0, 48, 8),
            HorizontalAlignment = isUser ? System.Windows.HorizontalAlignment.Right : System.Windows.HorizontalAlignment.Left
        };
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = sender,
            FontSize = 10,
            Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(165, 180, 252)),
            Margin = new Thickness(0, 0, 0, 2)
        });
        sp.Children.Add(new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12.5,
            Foreground = System.Windows.Media.Brushes.White
        });
        border.Child = sp;
        MessagesPanel.Children.Add(border);
        ChatScroll.ScrollToEnd();
    }

    private async void Send_Click(object sender, RoutedEventArgs e) => await SendCurrentAsync();

    private async void InputBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await SendCurrentAsync();
        }
    }

    private async Task SendCurrentAsync()
    {
        string msg = InputBox.Text.Trim();
        if (string.IsNullOrEmpty(msg)) return;
        InputBox.Text = "";
        SendBtn.IsEnabled = false;
        AppendBubble("主人", msg, isUser: true);

        string reply = await _persona.ChatAsync(_config, msg);
        AppendBubble("Gemini 娘", reply, isUser: false);
        _onReply(reply);
        SendBtn.IsEnabled = true;
        InputBox.Focus();
    }
}
