using System.Windows;
using PinNote.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace PinNote.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _settingsService;
    private readonly AiService _aiService;

    private static readonly (int Minutes, string Label)[] LeadTimeOptions =
    [
        (0, "Đúng giờ (0 phút)"),
        (15, "Trước 15 phút"),
        (30, "Trước 30 phút"),
        (60, "Trước 1 giờ"),
        (1440, "Trước 1 ngày")
    ];

    public SettingsWindow(SettingsService settingsService, AiService aiService)
    {
        InitializeComponent();

        _settingsService = settingsService;
        _aiService = aiService;

        GeminiModelCombo.ItemsSource = new[]
        {
            "gemini-3.5-flash-lite",
            "gemini-3.5-flash",
            "gemini-3.5-pro"
        };
        DeepSeekModelCombo.ItemsSource = new[]
        {
            "deepseek-chat",
            "deepseek-reasoner"
        };
        TextProviderCombo.ItemsSource = new[] { "Gemini", "DeepSeek" };
        LeadTimeCombo.ItemsSource = LeadTimeOptions.Select(x => x.Label).ToList();

        LoadCurrentValues();
    }

    private void LoadCurrentValues()
    {
        GeminiKeyBox.Password = _settingsService.GetGeminiApiKey();
        DeepSeekKeyBox.Password = _settingsService.GetDeepSeekApiKey();
        GeminiModelCombo.Text = _settingsService.Settings.GeminiModel;
        DeepSeekModelCombo.Text = _settingsService.Settings.DeepSeekModel;
        TextProviderCombo.SelectedItem = _settingsService.Settings.PreferredTextProvider;

        int idx = Array.FindIndex(LeadTimeOptions, x => x.Minutes == _settingsService.Settings.DefaultRemindBeforeMinutes);
        LeadTimeCombo.SelectedIndex = idx >= 0 ? idx : 2;
    }

    private async void TestGemini_Click(object sender, RoutedEventArgs e)
    {
        SetStatus("Đang kiểm tra kết nối Gemini...", isError: false);
        string model = string.IsNullOrWhiteSpace(GeminiModelCombo.Text) ? "gemini-3.5-flash-lite" : GeminiModelCombo.Text.Trim();
        var (ok, msg) = await _aiService.TestGeminiConnectionAsync(GeminiKeyBox.Password, model);
        SetStatus(msg, isError: !ok);
    }

    private async void TestDeepSeek_Click(object sender, RoutedEventArgs e)
    {
        SetStatus("Đang kiểm tra kết nối DeepSeek...", isError: false);
        string model = string.IsNullOrWhiteSpace(DeepSeekModelCombo.Text) ? "deepseek-chat" : DeepSeekModelCombo.Text.Trim();
        var (ok, msg) = await _aiService.TestDeepSeekConnectionAsync(DeepSeekKeyBox.Password, model);
        SetStatus(msg, isError: !ok);
    }

    private void SetStatus(string message, bool isError)
    {
        StatusText.Text = message;
        StatusText.Foreground = isError
            ? new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71))
            : new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80));
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _settingsService.Settings.GeminiModel = string.IsNullOrWhiteSpace(GeminiModelCombo.Text)
            ? "gemini-3.5-flash-lite"
            : GeminiModelCombo.Text.Trim();
        _settingsService.Settings.DeepSeekModel = string.IsNullOrWhiteSpace(DeepSeekModelCombo.Text)
            ? "deepseek-chat"
            : DeepSeekModelCombo.Text.Trim();
        _settingsService.Settings.PreferredTextProvider = TextProviderCombo.SelectedItem as string ?? "Gemini";

        int leadIdx = LeadTimeCombo.SelectedIndex;
        _settingsService.Settings.DefaultRemindBeforeMinutes =
            leadIdx >= 0 && leadIdx < LeadTimeOptions.Length ? LeadTimeOptions[leadIdx].Minutes : 30;

        _settingsService.SetGeminiApiKey(GeminiKeyBox.Password);
        _settingsService.SetDeepSeekApiKey(DeepSeekKeyBox.Password);

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
