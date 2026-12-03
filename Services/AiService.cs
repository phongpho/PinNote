using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using PinNote.Models;

namespace PinNote.Services;

public sealed class AiService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(45)
    };

    private readonly SettingsService _settingsService;

    public AiService(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public async Task<List<ReminderItem>> ExtractFromImageAsync(byte[] imageBytes, string mimeType, string? sourceNoteId = null)
    {
        string apiKey = _settingsService.GetGeminiApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Chưa cấu hình Google Gemini API Key. Hãy mở Cài đặt AI để nhập key.");

        string model = string.IsNullOrWhiteSpace(_settingsService.Settings.GeminiModel)
            ? "gemini-3.5-flash-lite"
            : _settingsService.Settings.GeminiModel;

        string prompt = BuildExtractionPrompt(isImage: true);
        string base64 = Convert.ToBase64String(imageBytes);

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new { inline_data = new { mime_type = mimeType, data = base64 } }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.1,
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        events = new
                        {
                            type = "ARRAY",
                            items = new
                            {
                                type = "OBJECT",
                                properties = new
                                {
                                    title = new { type = "STRING" },
                                    eventDateTimeIso = new { type = "STRING" },
                                    location = new { type = "STRING" },
                                    details = new { type = "STRING" }
                                },
                                required = new[] { "title", "eventDateTimeIso" }
                            }
                        }
                    },
                    required = new[] { "events" }
                }
            }
        };

        string rawJson = await SendGeminiRequestAsync(apiKey, model, payload);
        return ParseEventsJson(rawJson, _settingsService.Settings.DefaultRemindBeforeMinutes, sourceNoteId);
    }

    public async Task<List<ReminderItem>> ExtractFromTextAsync(string text, string? sourceNoteId = null)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Note chữ đang trống, không có nội dung để phân tích.");

        string preferred = _settingsService.Settings.PreferredTextProvider;
        string geminiKey = _settingsService.GetGeminiApiKey();
        string deepSeekKey = _settingsService.GetDeepSeekApiKey();

        bool useDeepSeek = string.Equals(preferred, "DeepSeek", StringComparison.OrdinalIgnoreCase)
            ? !string.IsNullOrWhiteSpace(deepSeekKey)
            : string.IsNullOrWhiteSpace(geminiKey) && !string.IsNullOrWhiteSpace(deepSeekKey);

        if (useDeepSeek)
        {
            string model = string.IsNullOrWhiteSpace(_settingsService.Settings.DeepSeekModel)
                ? "deepseek-chat"
                : _settingsService.Settings.DeepSeekModel;
            string rawJson = await SendDeepSeekRequestAsync(deepSeekKey, model, text);
            return ParseEventsJson(rawJson, _settingsService.Settings.DefaultRemindBeforeMinutes, sourceNoteId);
        }

        if (!string.IsNullOrWhiteSpace(geminiKey))
        {
            string model = string.IsNullOrWhiteSpace(_settingsService.Settings.GeminiModel)
                ? "gemini-3.5-flash-lite"
                : _settingsService.Settings.GeminiModel;

            var payload = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new object[]
                        {
                            new { text = BuildExtractionPrompt(isImage: false) + "\n\nNội dung ghi chú:\n" + text }
                        }
                    }
                },
                generationConfig = new
                {
                    temperature = 0.1,
                    responseMimeType = "application/json"
                }
            };

            string rawJson = await SendGeminiRequestAsync(geminiKey, model, payload);
            return ParseEventsJson(rawJson, _settingsService.Settings.DefaultRemindBeforeMinutes, sourceNoteId);
        }

        throw new InvalidOperationException("Chưa cấu hình API Key (Gemini hoặc DeepSeek). Hãy mở Cài đặt AI để nhập key.");
    }

    public async Task<(bool Ok, string Message)> TestGeminiConnectionAsync(string apiKey, string model)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return (false, "Vui lòng nhập Gemini API Key.");

        try
        {
            var payload = new
            {
                contents = new[] { new { parts = new[] { new { text = "Reply with OK" } } } }
            };
            await SendGeminiRequestAsync(apiKey.Trim(), model, payload);
            return (true, $"Kết nối Gemini ({model}) thành công!");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<(bool Ok, string Message)> TestDeepSeekConnectionAsync(string apiKey, string model)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return (false, "Vui lòng nhập DeepSeek API Key.");

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.deepseek.com/chat/completions");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
            var payload = new
            {
                model,
                messages = new[] { new { role = "user", content = "Reply with OK" } },
                max_tokens = 8
            };
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using HttpResponseMessage resp = await Http.SendAsync(req);
            string body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                return (false, $"Lỗi DeepSeek ({(int)resp.StatusCode}): {ExtractErrorMessage(body)}");

            return (true, $"Kết nối DeepSeek ({model}) thành công!");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string BuildExtractionPrompt(bool isImage)
    {
        string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm (dddd)", CultureInfo.InvariantCulture);
        string source = isImage ? "hình ảnh đính kèm (ví dụ lịch thi, thời khóa biểu, vé, deadline)" : "văn bản ghi chú";
        return
            $"Hôm nay là {now}. Hãy trích xuất TẤT CẢ các sự kiện, lịch thi, cuộc hẹn hoặc deadline từ {source}. " +
            "Với mỗi sự kiện, trả về JSON theo cấu trúc: " +
            "{\"events\":[{\"title\":\"tên ngắn gọn\",\"eventDateTimeIso\":\"YYYY-MM-DDTHH:mm:00\",\"location\":\"phòng/địa điểm nếu có\",\"details\":\"ghi chú thêm như mã môn, tiết học, số lượng\"}]}. " +
            "Nếu chỉ có ngày mà không có giờ, mặc định 08:00:00. Nếu có 'Tiết BD' (ví dụ Tiết 1 = 07:00, Tiết 3 = 09:00, Tiết 6 = 13:00), hãy suy ra giờ hợp lý. " +
            "Chỉ trả về JSON hợp lệ.";
    }

    private static async Task<string> SendGeminiRequestAsync(string apiKey, string model, object payload)
    {
        string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Add("x-goog-api-key", apiKey.Trim());
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using HttpResponseMessage resp = await Http.SendAsync(req);
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Lỗi Gemini ({(int)resp.StatusCode}): {ExtractErrorMessage(body)}");

        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("candidates", out JsonElement candidates) &&
            candidates.GetArrayLength() > 0 &&
            candidates[0].TryGetProperty("content", out JsonElement content) &&
            content.TryGetProperty("parts", out JsonElement parts) &&
            parts.GetArrayLength() > 0 &&
            parts[0].TryGetProperty("text", out JsonElement textEl))
        {
            return textEl.GetString() ?? "{}";
        }

        throw new InvalidOperationException("Gemini không trả về nội dung hợp lệ.");
    }

    private static async Task<string> SendDeepSeekRequestAsync(string apiKey, string model, string userText)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.deepseek.com/chat/completions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());

        var payload = new
        {
            model,
            messages = new object[]
            {
                new { role = "system", content = BuildExtractionPrompt(isImage: false) },
                new { role = "user", content = userText }
            },
            response_format = new { type = "json_object" },
            temperature = 0.1
        };

        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using HttpResponseMessage resp = await Http.SendAsync(req);
        string body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Lỗi DeepSeek ({(int)resp.StatusCode}): {ExtractErrorMessage(body)}");

        using JsonDocument doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("choices", out JsonElement choices) &&
            choices.GetArrayLength() > 0 &&
            choices[0].TryGetProperty("message", out JsonElement msg) &&
            msg.TryGetProperty("content", out JsonElement contentEl))
        {
            return contentEl.GetString() ?? "{}";
        }

        throw new InvalidOperationException("DeepSeek không trả về nội dung hợp lệ.");
    }

    public static List<ReminderItem> ParseEventsJson(string rawJson, int defaultRemindBefore, string? sourceNoteId = null)
    {
        string cleaned = rawJson.Trim();
        if (cleaned.StartsWith("```"))
        {
            int firstNewline = cleaned.IndexOf('\n');
            if (firstNewline >= 0)
                cleaned = cleaned[(firstNewline + 1)..];
            if (cleaned.EndsWith("```"))
                cleaned = cleaned[..^3];
            cleaned = cleaned.Trim();
        }

        var results = new List<ReminderItem>();
        using JsonDocument doc = JsonDocument.Parse(cleaned);
        if (!doc.RootElement.TryGetProperty("events", out JsonElement eventsEl) ||
            eventsEl.ValueKind != JsonValueKind.Array)
        {
            return results;
        }

        foreach (JsonElement ev in eventsEl.EnumerateArray())
        {
            string title = ev.TryGetProperty("title", out JsonElement t) ? t.GetString() ?? "" : "";
            string dateStr = ev.TryGetProperty("eventDateTimeIso", out JsonElement d) ? d.GetString() ?? "" : "";
            string location = ev.TryGetProperty("location", out JsonElement l) ? l.GetString() ?? "" : "";
            string details = ev.TryGetProperty("details", out JsonElement dt) ? dt.GetString() ?? "" : "";

            if (string.IsNullOrWhiteSpace(title))
                continue;

            if (!DateTime.TryParse(dateStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTime parsedTime))
            {
                parsedTime = DateTime.Today.AddDays(1).AddHours(8);
            }

            results.Add(new ReminderItem
            {
                Title = title.Trim(),
                EventTime = parsedTime,
                Location = location.Trim(),
                Details = details.Trim(),
                RemindBeforeMinutes = defaultRemindBefore,
                SourceNoteId = sourceNoteId
            });
        }

        return results;
    }

    private static string ExtractErrorMessage(string body)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out JsonElement err) &&
                err.TryGetProperty("message", out JsonElement msg))
            {
                return msg.GetString() ?? body;
            }
        }
        catch
        {
            // Return raw snippet below.
        }

        return body.Length > 180 ? body[..180] : body;
    }
}
