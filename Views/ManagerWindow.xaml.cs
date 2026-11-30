using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using PinNote.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace PinNote.Views;

public partial class ManagerWindow : Window
{
    private readonly NoteManager _manager;
    private readonly Action _exitAction;
    private bool _allowClose;

    public ManagerWindow(NoteManager manager, Action exitAction)
    {
        InitializeComponent();

        _manager = manager;
        _exitAction = exitAction;

        _manager.NotesChanged += () => Dispatcher.Invoke(RefreshList);

        PreviewKeyDown += ManagerWindow_PreviewKeyDown;
        DragOver += ManagerWindow_DragOver;
        Drop += ManagerWindow_Drop;

        RefreshList();
    }

    public void ForceClose()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    public void RefreshList()
    {
        var items = new List<NoteRowViewModel>();
        IReadOnlyList<NoteWindow> windows = _manager.Windows;

        for (int i = 0; i < windows.Count; i++)
        {
            NoteWindow win = windows[i];
            BitmapSource? bmp = win.CurrentBitmap;
            string sizeInfo;
            string badgeText;

            if (win.Item.IsTextNote)
            {
                string preview = (win.Item.TextContent ?? string.Empty).Replace("\r", "").Replace("\n", " ").Trim();
                if (preview.Length > 48)
                    preview = preview[..48] + "...";
                sizeInfo = string.IsNullOrEmpty(preview) ? "Note chữ (trống)" : $"\"{preview}\"";
                badgeText = "Aa";
            }
            else if (bmp is not null)
            {
                sizeInfo = $"Gốc: {bmp.PixelWidth} × {bmp.PixelHeight} px  |  Hiển thị: {Math.Round(win.Width)} × {Math.Round(win.Height)}";
                badgeText = string.Empty;
            }
            else
            {
                sizeInfo = "Note trống (chưa có ảnh)";
                badgeText = "Trống";
            }

            string mode = win.Item.AlwaysOnTop ? "Luôn nổi trên cùng" : "Ghim trên Desktop";
            string vis = win.Item.IsVisible ? "Đang hiện" : "Đang ẩn";

            items.Add(new NoteRowViewModel
            {
                Window = win,
                Thumbnail = bmp,
                EmptyBadgeVisibility = bmp is null ? Visibility.Visible : Visibility.Collapsed,
                EmptyBadgeText = badgeText,
                Title = win.Item.IsTextNote ? $"Note chữ #{i + 1}" : $"Note #{i + 1}",
                Subtitle = sizeInfo,
                StatusText = $"{mode}  •  {vis}  •  Độ mờ {Math.Round(win.Item.Opacity * 100)}%",
                VisibilityButtonText = win.Item.IsVisible ? "Ẩn" : "Hiện",
                PinButtonText = win.Item.AlwaysOnTop ? "Đã ghim" : "Ghim",
                PinButtonBackground = win.Item.AlwaysOnTop
                    ? new SolidColorBrush(Color.FromRgb(37, 99, 235))
                    : new SolidColorBrush(Color.FromRgb(39, 39, 42))
            });
        }

        NotesItemsControl.ItemsSource = items;
        EmptyListText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = $"Tổng: {items.Count} note";
        ToggleAllButton.Content = _manager.AreNotesVisible ? "Ẩn tất cả" : "Hiện tất cả";
        StartupCheckBox.IsChecked = StartupService.IsAutoStartEnabled();
    }

    private void ManagerWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            _manager.CreateNoteFromClipboard();
            e.Handled = true;
        }
    }

    private void ManagerWindow_DragOver(object sender, DragEventArgs e)
    {
        bool hasImage = false;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            hasImage = files.Any(StorageService.IsSupportedImageFile);
        }

        e.Effects = hasImage ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void ManagerWindow_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (string file in files.Where(StorageService.IsSupportedImageFile))
            {
                _manager.CreateNoteFromFile(file);
            }
        }
    }

    private void NewFromClipboard_Click(object sender, RoutedEventArgs e) => _manager.CreateNoteFromClipboard();

    private void NewFromFile_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Chọn ảnh để tạo Note",
            Filter = "Image Files|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif;*.tif;*.tiff|All Files|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            foreach (string file in dialog.FileNames)
            {
                _manager.CreateNoteFromFile(file);
            }
        }
    }

    private void NewTextNote_Click(object sender, RoutedEventArgs e) => _manager.CreateTextNote();

    private void NewEmpty_Click(object sender, RoutedEventArgs e) => _manager.CreateEmptyNote();

    private void ToggleAll_Click(object sender, RoutedEventArgs e) => _manager.ToggleAllVisibility();

    private void RowToggleVisible_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NoteWindow win })
        {
            win.SetNoteVisibility(!win.Item.IsVisible);
        }
    }

    private void RowTogglePin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NoteWindow win })
        {
            win.TogglePinPublic();
        }
    }

    private void RowResetSize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NoteWindow win })
        {
            win.ResetToOriginalSizePublic();
        }
    }

    private void RowDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: NoteWindow win })
        {
            _manager.CloseNote(win);
        }
    }

    private void StartupCheckBox_Click(object sender, RoutedEventArgs e)
    {
        StartupService.SetAutoStart(StartupCheckBox.IsChecked == true);
    }

    private void ExitApp_Click(object sender, RoutedEventArgs e) => _exitAction();

    private sealed class NoteRowViewModel
    {
        public required NoteWindow Window { get; init; }
        public BitmapSource? Thumbnail { get; init; }
        public Visibility EmptyBadgeVisibility { get; init; }
        public string EmptyBadgeText { get; init; } = string.Empty;
        public required string Title { get; init; }
        public required string Subtitle { get; init; }
        public required string StatusText { get; init; }
        public required string VisibilityButtonText { get; init; }
        public required string PinButtonText { get; init; }
        public Brush PinButtonBackground { get; init; } = Brushes.Transparent;
    }
}
