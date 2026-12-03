namespace PinNote.Models;

public sealed class AppSettings
{
    public string EncryptedGeminiApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-3.5-flash-lite";
    public string EncryptedDeepSeekApiKey { get; set; } = string.Empty;
    public string DeepSeekModel { get; set; } = "deepseek-chat";
    public string PreferredTextProvider { get; set; } = "Gemini";
    public int DefaultRemindBeforeMinutes { get; set; } = 30;
}
