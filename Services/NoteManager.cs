using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PinNote.Models;
using PinNote.Views;
using MessageBox = System.Windows.MessageBox;

namespace PinNote.Services;

public sealed class NoteManager
{
    private readonly StorageService _storage;
    private readonly AiService? _aiService;
    private readonly ReminderService? _reminderService;
    private readonly List<NoteWindow> _windows = [];
    private readonly DispatcherTimer _saveTimer;
    private bool _notesVisible = true;

    public event Action<string>? NotifyMessage;
    public event Action? NotesChanged;

    public IReadOnlyList<NoteWindow> Windows => _windows;
    public bool AreNotesVisible => _notesVisible;

    public NoteManager(StorageService storage, AiService? aiService = null, ReminderService? reminderService = null)
    {
        _storage = storage;
        _aiService = aiService;
        _reminderService = reminderService;
        _saveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(300)
        };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            FlushSave();
        };
    }

    public void NotifyNotesChanged() => NotesChanged?.Invoke();

    public void RestoreOrCreateInitial()
    {
        List<NoteItem> saved = _storage.LoadNotes();
        foreach (NoteItem item in saved)
        {
            SpawnWindow(item);
        }
    }

    public void CreateEmptyNote()
    {
        var (left, top) = GetNextCascadePosition();
        var item = new NoteItem
        {
            Left = left,
            Top = top,
            Width = 320,
            Height = 200
        };

        SpawnWindow(item);
        RequestSave();
    }

    public void CreateTextNote(string initialText = "")
    {
        var (left, top) = GetNextCascadePosition();
        var item = new NoteItem
        {
            IsTextNote = true,
            TextContent = initialText,
            Left = left,
            Top = top,
            Width = 280,
            Height = 200
        };

        SpawnWindow(item);
        RequestSave();
    }

    public void CreateNoteFromFile(string filePath)
    {
        if (!StorageService.IsSupportedImageFile(filePath))
            return;

        var (left, top) = GetNextCascadePosition();
        var item = new NoteItem
        {
            Left = left,
            Top = top
        };

        NoteWindow win = SpawnWindow(item);
        win.SetImageFromFile(filePath);
    }

    public void CreateNoteFromClipboard()
    {
        if (System.Windows.Clipboard.ContainsImage())
        {
            BitmapSource? img = System.Windows.Clipboard.GetImage();
            if (img is not null)
            {
                var (left, top) = GetNextCascadePosition();
                var item = new NoteItem { Left = left, Top = top };
                NoteWindow win = SpawnWindow(item);
                win.SetImageFromClipboard(img);
                return;
            }
        }

        if (System.Windows.Clipboard.ContainsFileDropList())
        {
            var files = System.Windows.Clipboard.GetFileDropList();
            foreach (string? file in files)
            {
                if (file is not null && StorageService.IsSupportedImageFile(file))
                {
                    CreateNoteFromFile(file);
                    return;
                }
            }
        }

        NotifyMessage?.Invoke("Clipboard chưa có ảnh. Hãy cắt ảnh bằng Win + Shift + S rồi thử lại.");
    }

    public void ToggleAllVisibility()
    {
        _notesVisible = !_notesVisible;
        foreach (NoteWindow win in _windows)
        {
            if (_notesVisible && win.Item.IsVisible)
                win.Show();
            else
                win.Hide();
        }

        NotifyNotesChanged();
    }

    public void CloseNote(NoteWindow window)
    {
        if (_windows.Remove(window))
        {
            _storage.DeleteImage(window.Item.ImageFileName);
            _storage.DeleteRichDocument(window.Item.Id);
            window.Close();
            FlushSave();
            NotifyNotesChanged();
        }
    }

    public void RequestSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void FlushSave()
    {
        _saveTimer.Stop();
        foreach (NoteWindow win in _windows)
        {
            win.SaveRichContentIfNeeded();
        }
        _storage.SaveNotes(_windows.Select(w => w.Item));
    }

    private NoteWindow SpawnWindow(NoteItem item)
    {
        var win = new NoteWindow(item, _storage, this);
        _windows.Add(win);
        if (_notesVisible && item.IsVisible)
        {
            win.Show();
        }

        NotifyNotesChanged();
        return win;
    }

    private (double Left, double Top) GetNextCascadePosition()
    {
        Rect workArea = SystemParameters.WorkArea;
        int offset = (_windows.Count % 8) * 28;
        return (workArea.Left + 80 + offset, workArea.Top + 80 + offset);
    }

    public async Task AnalyzeNoteWithAiAsync(NoteWindow window)
    {
        if (_aiService is null || _reminderService is null)
            return;

        try
        {
            List<ReminderItem> extracted;
            if (window.Item.IsTextNote)
            {
                string text = window.GetFullPlainText();
                extracted = await _aiService.ExtractFromTextAsync(text, window.NoteId);
            }
            else if (window.CurrentBitmap is not null)
            {
                byte[] bytes = EncodeBitmapToPng(window.CurrentBitmap);
                extracted = await _aiService.ExtractFromImageAsync(bytes, "image/png", window.NoteId);
            }
            else
            {
                MessageBox.Show("Note này chưa có ảnh hoặc nội dung chữ để AI phân tích.", "PinNote AI", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            ShowPreviewAndSave(extracted);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Lỗi AI", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public async Task AnalyzeImageBytesWithAiAsync(byte[] imageBytes, string mimeType)
    {
        if (_aiService is null || _reminderService is null)
            return;

        try
        {
            List<ReminderItem> extracted = await _aiService.ExtractFromImageAsync(imageBytes, mimeType);
            ShowPreviewAndSave(extracted);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Lỗi AI", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ShowPreviewAndSave(List<ReminderItem> extracted)
    {
        if (_reminderService is null)
            return;

        if (extracted.Count == 0)
        {
            MessageBox.Show("AI không tìm thấy sự kiện hay lịch hẹn nào trong nội dung này.", "PinNote AI", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var preview = new AiReminderPreviewWindow(extracted);
        if (preview.ShowDialog() == true && preview.SelectedReminders.Count > 0)
        {
            _reminderService.AddReminders(preview.SelectedReminders);
            NotifyMessage?.Invoke($"Đã lưu {preview.SelectedReminders.Count} lịch nhắc thông minh.");

            if (preview.AlsoCreateTextNote)
            {
                string summary = string.Join("\n", preview.SelectedReminders.Select(r =>
                {
                    string loc = string.IsNullOrWhiteSpace(r.Location) ? "" : $" ({r.Location})";
                    return $"• {r.EventTime:dd/MM HH:mm} — {r.Title}{loc}";
                }));
                CreateTextNote(summary);
            }
        }
    }

    public static byte[] EncodeBitmapToPng(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }
}
