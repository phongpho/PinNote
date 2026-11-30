using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PinNote.Interop;
using PinNote.Models;
using PinNote.Services;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace PinNote.Views;

public partial class NoteWindow : Window
{
    private readonly NoteItem _item;
    private readonly StorageService _storage;
    private readonly NoteManager _manager;

    private BitmapSource? _currentBitmap;
    private double _aspectRatio;
    private IntPtr _hwnd;
    private bool _isInitializingText;

    public string NoteId => _item.Id;
    public NoteItem Item => _item;
    public BitmapSource? CurrentBitmap => _currentBitmap;

    public NoteWindow(NoteItem item, StorageService storage, NoteManager manager)
    {
        InitializeComponent();

        _item = item;
        _storage = storage;
        _manager = manager;

        Left = _item.Left;
        Top = _item.Top;
        Width = _item.Width;
        Height = _item.Height;
        Opacity = Math.Clamp(_item.Opacity, 0.2, 1.0);

        MouseEnter += (_, _) =>
        {
            HoverOverlay.Visibility = Visibility.Visible;
            ResizeThumb.Visibility = Visibility.Visible;
        };
        MouseLeave += (_, _) =>
        {
            HoverOverlay.Visibility = Visibility.Collapsed;
            ResizeThumb.Visibility = Visibility.Collapsed;
        };

        PreviewKeyDown += NoteWindow_PreviewKeyDown;
        PreviewMouseWheel += NoteWindow_PreviewMouseWheel;
        DragOver += NoteWindow_DragOver;
        Drop += NoteWindow_Drop;

        LoadExistingContent();
        UpdatePinVisuals();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _hwnd = new WindowInteropHelper(this).Handle;
        Win32Interop.HideFromAltTab(_hwnd);

        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        ApplyZOrder();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_WINDOWPOSCHANGING && !_item.AlwaysOnTop)
        {
            var wp = Marshal.PtrToStructure<Win32Interop.WINDOWPOS>(lParam);
            wp.hwndInsertAfter = Win32Interop.HWND_BOTTOM;
            wp.flags &= ~Win32Interop.SWP_NOZORDER;
            Marshal.StructureToPtr(wp, lParam, fDeleteOld: false);
        }

        return IntPtr.Zero;
    }

    private void ApplyZOrder()
    {
        Topmost = _item.AlwaysOnTop;
        if (!_item.AlwaysOnTop && _hwnd != IntPtr.Zero)
        {
            Win32Interop.SendToDesktopBottom(_hwnd);
        }
    }

    private void UpdatePinVisuals()
    {
        PinMenuItem.IsChecked = _item.AlwaysOnTop;
        PinButton.Background = _item.AlwaysOnTop
            ? new SolidColorBrush(Color.FromArgb(0xE0, 0x25, 0x63, 0xEB))
            : new SolidColorBrush(Color.FromArgb(0xB0, 0x1E, 0x1E, 0x1E));
        PinButton.ToolTip = _item.AlwaysOnTop ? "Pinned on Top (Click to Unpin)" : "Desktop Mode (Click to Pin on Top)";
    }

    private void LoadExistingContent()
    {
        if (_item.IsTextNote)
        {
            ActivateTextNoteMode(focusEditor: false);
            return;
        }

        BitmapSource? bitmap = _storage.LoadBitmap(_item.ImageFileName);
        if (bitmap is not null)
        {
            SetBitmap(bitmap, applyDefaultSize: false);
        }
        else
        {
            NoteImage.Source = null;
            TextNoteContainer.Visibility = Visibility.Collapsed;
            EmptyPlaceholder.Visibility = Visibility.Visible;
            ResetSizeMenuItem.IsEnabled = false;
            TextStyleMenuItem.Visibility = Visibility.Collapsed;
            FontSizeMenuItem.Visibility = Visibility.Collapsed;
        }
    }

    private void ActivateTextNoteMode(bool focusEditor)
    {
        _item.IsTextNote = true;
        _currentBitmap = null;
        NoteImage.Source = null;
        EmptyPlaceholder.Visibility = Visibility.Collapsed;
        TextNoteContainer.Visibility = Visibility.Visible;
        ResetSizeMenuItem.IsEnabled = false;
        TextStyleMenuItem.Visibility = Visibility.Visible;
        FontSizeMenuItem.Visibility = Visibility.Visible;

        _isInitializingText = true;
        NoteTextBox.Text = _item.TextContent ?? string.Empty;
        NoteTextBox.FontSize = Math.Clamp(_item.FontSize, 10, 36);
        ApplyTextNoteTheme(_item.BackgroundColor);
        _isInitializingText = false;

        if (focusEditor)
        {
            Dispatcher.BeginInvoke(() => NoteTextBox.Focus());
        }
    }

    private void ApplyTextNoteTheme(string? hexColor)
    {
        string colorCode = string.IsNullOrWhiteSpace(hexColor) ? "#202024" : hexColor;
        _item.BackgroundColor = colorCode;

        Color bg = Color.FromRgb(0x20, 0x20, 0x24);
        try
        {
            if (ColorConverter.ConvertFromString(colorCode) is Color parsed)
                bg = parsed;
        }
        catch
        {
            // Fallback to default dark color.
        }

        TextNoteContainer.Background = new SolidColorBrush(bg);

        // Choose crisp dark or light text based on perceived luminance.
        double luminance = (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255.0;
        Brush fg = luminance > 0.6
            ? new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B))
            : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF5));
        Brush subtleFg = luminance > 0.6
            ? new SolidColorBrush(Color.FromArgb(0x99, 0x18, 0x18, 0x1B))
            : new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));

        NoteTextBox.Foreground = fg;
        NoteTextBox.CaretBrush = fg;
        TextDragLabel.Foreground = subtleFg;
    }

    public void SetImageFromFile(string filePath)
    {
        if (!StorageService.IsSupportedImageFile(filePath))
            return;

        _item.IsTextNote = false;
        _item.TextContent = null;

        string? oldFile = _item.ImageFileName;
        string savedName = _storage.SaveImageFromFile(filePath, _item.Id);
        _item.ImageFileName = savedName;

        if (!string.IsNullOrWhiteSpace(oldFile) &&
            !string.Equals(oldFile, savedName, StringComparison.OrdinalIgnoreCase))
        {
            _storage.DeleteImage(oldFile);
        }

        BitmapSource? bitmap = _storage.LoadBitmap(savedName);
        if (bitmap is not null)
        {
            SetBitmap(bitmap, applyDefaultSize: true);
            _manager.RequestSave();
        }
    }

    public void SetImageFromClipboard(BitmapSource source)
    {
        _item.IsTextNote = false;
        _item.TextContent = null;

        string? oldFile = _item.ImageFileName;
        string savedName = _storage.SaveImageFromClipboard(source, _item.Id);
        _item.ImageFileName = savedName;

        if (!string.IsNullOrWhiteSpace(oldFile) &&
            !string.Equals(oldFile, savedName, StringComparison.OrdinalIgnoreCase))
        {
            _storage.DeleteImage(oldFile);
        }

        BitmapSource? bitmap = _storage.LoadBitmap(savedName);
        if (bitmap is not null)
        {
            SetBitmap(bitmap, applyDefaultSize: true);
            _manager.RequestSave();
        }
    }

    private void SetBitmap(BitmapSource bitmap, bool applyDefaultSize)
    {
        _currentBitmap = bitmap;
        _aspectRatio = bitmap.PixelHeight > 0
            ? (double)bitmap.PixelWidth / bitmap.PixelHeight
            : 1.0;

        NoteImage.Source = bitmap;
        TextNoteContainer.Visibility = Visibility.Collapsed;
        EmptyPlaceholder.Visibility = Visibility.Collapsed;
        ResetSizeMenuItem.IsEnabled = true;
        TextStyleMenuItem.Visibility = Visibility.Collapsed;
        FontSizeMenuItem.Visibility = Visibility.Collapsed;

        if (applyDefaultSize)
        {
            ApplyOriginalSize(fitToScreen: true);
        }

        _manager.NotifyNotesChanged();
    }

    private void ApplyOriginalSize(bool fitToScreen)
    {
        if (_currentBitmap is null)
            return;

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        double targetW = _currentBitmap.PixelWidth / scaleX;
        double targetH = _currentBitmap.PixelHeight / scaleY;

        if (fitToScreen)
        {
            Rect workArea = SystemParameters.WorkArea;
            double maxW = workArea.Width * 0.85;
            double maxH = workArea.Height * 0.85;

            if (targetW > maxW || targetH > maxH)
            {
                double factor = Math.Min(maxW / targetW, maxH / targetH);
                targetW *= factor;
                targetH *= factor;
            }
        }

        Width = Math.Max(80, Math.Round(targetW));
        Height = Math.Max(60, Math.Round(targetH));

        ClampToWorkArea();
        SyncBoundsToItem();
    }

    private void ClampToWorkArea()
    {
        Rect workArea = SystemParameters.WorkArea;
        if (Left + Width > workArea.Right)
            Left = Math.Max(workArea.Left, workArea.Right - Width);
        if (Top + Height > workArea.Bottom)
            Top = Math.Max(workArea.Top, workArea.Bottom - Height);
        if (Left < workArea.Left)
            Left = workArea.Left;
        if (Top < workArea.Top)
            Top = workArea.Top;
    }

    private void SyncBoundsToItem()
    {
        _item.Left = Left;
        _item.Top = Top;
        _item.Width = Width;
        _item.Height = Height;
    }

    private void NoteImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        try
        {
            DragMove();
            SyncBoundsToItem();
            _manager.RequestSave();
        }
        catch
        {
            // Ignore DragMove exceptions if mouse button was released early.
        }
    }

    private void ResizeThumb_DragDelta(object sender, DragDeltaEventArgs e)
    {
        double newW = Math.Max(120, Width + e.HorizontalChange);
        double newH;

        if (!_item.IsTextNote && _currentBitmap is not null && _aspectRatio > 0)
        {
            newW = Math.Max(80, Width + e.HorizontalChange);
            newH = newW / _aspectRatio;
            if (newH < 60)
            {
                newH = 60;
                newW = newH * _aspectRatio;
            }
        }
        else
        {
            newH = Math.Max(80, Height + e.VerticalChange);
        }

        Width = Math.Round(newW);
        Height = Math.Round(newH);
        SyncBoundsToItem();
        _manager.RequestSave();
    }

    private void NoteWindow_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_item.IsTextNote)
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                double nextSize = Math.Clamp(_item.FontSize + (e.Delta > 0 ? 1 : -1), 10, 36);
                _item.FontSize = nextSize;
                NoteTextBox.FontSize = nextSize;
                _manager.RequestSave();
                e.Handled = true;
            }

            return;
        }

        if (_currentBitmap is null || _aspectRatio <= 0)
            return;

        double factor = e.Delta > 0 ? 1.05 : (1.0 / 1.05);
        double maxW = SystemParameters.VirtualScreenWidth * 0.95;
        double newW = Math.Clamp(Width * factor, 80, maxW);
        double newH = newW / _aspectRatio;

        if (newH < 60)
        {
            newH = 60;
            newW = newH * _aspectRatio;
        }

        Width = Math.Round(newW);
        Height = Math.Round(newH);
        SyncBoundsToItem();
        _manager.RequestSave();
        e.Handled = true;
    }

    private void NoteWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            // In text note mode, let TextBox handle regular text paste unless clipboard only has an image.
            if (_item.IsTextNote && NoteTextBox.IsKeyboardFocusWithin && System.Windows.Clipboard.ContainsText())
                return;

            TryPasteClipboardIntoThisNote();
            e.Handled = true;
        }
    }

    private void NoteWindow_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = TryGetDroppedImagePath(e.Data, out _) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void NoteWindow_Drop(object sender, DragEventArgs e)
    {
        if (TryGetDroppedImagePath(e.Data, out string? path) && path is not null)
        {
            SetImageFromFile(path);
        }
    }

    private static bool TryGetDroppedImagePath(System.Windows.IDataObject data, out string? filePath)
    {
        filePath = null;
        if (!data.GetDataPresent(DataFormats.FileDrop))
            return false;

        if (data.GetData(DataFormats.FileDrop) is string[] files)
        {
            foreach (string file in files)
            {
                if (StorageService.IsSupportedImageFile(file))
                {
                    filePath = file;
                    return true;
                }
            }
        }

        return false;
    }

    private void TryPasteClipboardIntoThisNote()
    {
        if (System.Windows.Clipboard.ContainsImage())
        {
            BitmapSource? img = System.Windows.Clipboard.GetImage();
            if (img is not null)
            {
                SetImageFromClipboard(img);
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
                    SetImageFromFile(file);
                    return;
                }
            }
        }

        if (!_item.IsTextNote && System.Windows.Clipboard.ContainsText())
        {
            _item.TextContent = System.Windows.Clipboard.GetText();
            ActivateTextNoteMode(focusEditor: true);
            _manager.RequestSave();
            _manager.NotifyNotesChanged();
        }
    }

    private void NoteTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_isInitializingText)
            return;

        _item.TextContent = NoteTextBox.Text;
        _manager.RequestSave();
    }

    private void NoteTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _manager.NotifyNotesChanged();
    }

    private void SwitchToTextNote_Click(object sender, RoutedEventArgs e)
    {
        ActivateTextNoteMode(focusEditor: true);
        _manager.RequestSave();
        _manager.NotifyNotesChanged();
    }

    public void TogglePinPublic() => TogglePin();

    public void ResetToOriginalSizePublic()
    {
        if (_item.IsTextNote)
            return;

        ApplyOriginalSize(fitToScreen: false);
        _manager.RequestSave();
        _manager.NotifyNotesChanged();
    }

    public void SetNoteVisibility(bool visible)
    {
        _item.IsVisible = visible;
        if (visible)
            Show();
        else
            Hide();

        _manager.RequestSave();
        _manager.NotifyNotesChanged();
    }

    private void TogglePin()
    {
        _item.AlwaysOnTop = !_item.AlwaysOnTop;
        ApplyZOrder();
        UpdatePinVisuals();
        _manager.RequestSave();
        _manager.NotifyNotesChanged();
    }

    private void PinButton_Click(object sender, RoutedEventArgs e) => TogglePin();

    private void PinMenuItem_Click(object sender, RoutedEventArgs e) => TogglePin();

    private void ResetSizeMenuItem_Click(object sender, RoutedEventArgs e) => ResetToOriginalSizePublic();

    private void ColorMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.MenuItem { Tag: string hex })
        {
            ApplyTextNoteTheme(hex);
            _manager.RequestSave();
        }
    }

    private void FontSizeMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.MenuItem { Tag: string sizeStr } &&
            double.TryParse(sizeStr, CultureInfo.InvariantCulture, out double fontSize))
        {
            _item.FontSize = fontSize;
            NoteTextBox.FontSize = fontSize;
            _manager.RequestSave();
        }
    }

    private void OpacityMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.MenuItem menuItem &&
            menuItem.Tag is string tagStr &&
            double.TryParse(tagStr, CultureInfo.InvariantCulture, out double opacity))
        {
            _item.Opacity = opacity;
            Opacity = opacity;
            _manager.RequestSave();
            _manager.NotifyNotesChanged();
        }
    }

    private void PasteIntoNoteMenuItem_Click(object sender, RoutedEventArgs e) => TryPasteClipboardIntoThisNote();

    private void OpenFileMenuItem_Click(object sender, RoutedEventArgs e) => PromptOpenImageFile();

    private void OpenFileButton_Click(object sender, RoutedEventArgs e) => PromptOpenImageFile();

    private void PromptOpenImageFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Chọn ảnh cho Note",
            Filter = "Image Files|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif;*.tif;*.tiff|All Files|*.*"
        };

        if (dialog.ShowDialog(this) == true)
        {
            SetImageFromFile(dialog.FileName);
        }
    }

    private void NewFromClipboardMenuItem_Click(object sender, RoutedEventArgs e) => _manager.CreateNoteFromClipboard();

    private void CloseButton_Click(object sender, RoutedEventArgs e) => _manager.CloseNote(this);

    private void CloseMenuItem_Click(object sender, RoutedEventArgs e) => _manager.CloseNote(this);
}
