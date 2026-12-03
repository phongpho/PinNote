using System.IO;
using System.Text.Json;
using PinNote.Interop;
using PinNote.Models;

namespace PinNote.Services;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _settingsPath;
    private AppSettings _settings;

    public SettingsService()
    {
        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PinNote");
        Directory.CreateDirectory(appDataDir);
        _settingsPath = Path.Combine(appDataDir, "settings.json");
        _settings = Load();
    }

    public AppSettings Settings => _settings;

    public string GetGeminiApiKey() => Win32Interop.UnprotectString(_settings.EncryptedGeminiApiKey);

    public void SetGeminiApiKey(string plainKey)
    {
        _settings.EncryptedGeminiApiKey = Win32Interop.ProtectString(plainKey.Trim());
        Save();
    }

    public string GetDeepSeekApiKey() => Win32Interop.UnprotectString(_settings.EncryptedDeepSeekApiKey);

    public void SetDeepSeekApiKey(string plainKey)
    {
        _settings.EncryptedDeepSeekApiKey = Win32Interop.ProtectString(plainKey.Trim());
        Save();
    }

    public void Save()
    {
        string json = JsonSerializer.Serialize(_settings, JsonOptions);
        File.WriteAllText(_settingsPath, json);
    }

    private AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
            return new AppSettings();

        try
        {
            string json = File.ReadAllText(_settingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }
}
