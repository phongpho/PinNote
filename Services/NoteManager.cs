using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PinNote.Models;
using PinNote.Views;

namespace PinNote.Services;

public sealed class NoteManager
{
    private readonly StorageService _storage;
    private readonly List<NoteWindow> _windows = [];
    private readonly DispatcherTimer _saveTimer;
    private bool _notesVisible = true;

    public event Action<string>? NotifyMessage;
    public event Action? NotesChanged;

    public IReadOnlyList<NoteWindow> Windows => _windows;
    public bool AreNotesVisible => _notesVisible;

    public NoteManager(StorageService storage)
    {
        _storage = storage;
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
        if (saved.Count == 0)
        {
            CreateEmptyNote();
            return;
        }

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
}
