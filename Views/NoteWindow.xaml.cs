using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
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
using DataObject = System.Windows.DataObject;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using FontFamily = System.Windows.Media.FontFamily;
using Image = System.Windows.Controls.Image;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace PinNote.Views;

public partial class NoteWindow : Window
{
    private static readonly string[] FontOptions =
    [
        "Segoe UI", "Arial", "Calibri", "Times New Roman", "Georgia", "Consolas", "Verdana", "Tahoma"
    ];

    private static readonly double[] SizeOptions = [11, 12, 14, 16, 18, 20, 24, 28];

    private readonly NoteItem _item;
    private readonly StorageService _storage;
    private readonly NoteManager _manager;

    private BitmapSource? _currentBitmap;
    private double _aspectRatio;
    private IntPtr _hwnd;
    private bool _isInitializingText;
    private bool _isSyncingToolbar;
    private bool _richContentDirty;
    private Image? _selectedInlineImage;
    private InlineImageAdorner? _selectedImageAdorner;

    public string NoteId => _item.Id;
    public NoteItem Item => _item;
    public BitmapSource? CurrentBitmap => _currentBitmap;

    public NoteWindow(NoteItem item, StorageService storage, NoteManager manager)
    {
        InitializeComponent();

        _item = item;
        _storage = storage;
        _manager = manager;

        FontFamilyCombo.ItemsSource = FontOptions;
        FontSizeCombo.ItemsSource = SizeOptions;

        Left = _item.Left;
        Top = _item.Top;
        Width = _item.Width;
        Height = _item.Height;
        Opacity = Math.Clamp(_item.Opacity, 0.2, 1.0);

        MouseEnter += (_, _) =>
        {
            HoverOverlay.Visibility = Visibility.Visible;
            ResizeThumb.Visibility = Visibility.Visible;
            UpdateFormatToolbarVisibility();
        };
        MouseLeave += (_, _) =>
        {
            HoverOverlay.Visibility = Visibility.Collapsed;
            ResizeThumb.Visibility = Visibility.Collapsed;
            UpdateFormatToolbarVisibility();
        };

        NoteRichTextBox.GotKeyboardFocus += (_, _) => UpdateFormatToolbarVisibility();
        NoteRichTextBox.LostKeyboardFocus += (_, _) => UpdateFormatToolbarVisibility();
        NoteRichTextBox.PreviewMouseLeftButtonDown += NoteRichTextBox_PreviewMouseLeftButtonDown;
        NoteRichTextBox.PreviewDragOver += NoteWindow_DragOver;
        NoteRichTextBox.PreviewDrop += NoteWindow_Drop;
        DataObject.AddPastingHandler(NoteRichTextBox, OnRichTextPaste);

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

    private void UpdateFormatToolbarVisibility()
    {
        if (!_item.IsTextNote)
        {
            FormatToolbar.Visibility = Visibility.Collapsed;
            return;
        }

        bool show = IsMouseOver || NoteRichTextBox.IsKeyboardFocusWithin || FormatToolbar.IsKeyboardFocusWithin;
        FormatToolbar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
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
            TextThemeMenuItem.Visibility = Visibility.Collapsed;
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
        TextThemeMenuItem.Visibility = Visibility.Visible;

        _isInitializingText = true;
        NoteRichTextBox.FontFamily = new FontFamily(string.IsNullOrWhiteSpace(_item.FontFamily) ? "Segoe UI" : _item.FontFamily);
        NoteRichTextBox.FontSize = Math.Clamp(_item.FontSize, 10, 36);

        bool loaded = _storage.LoadRichDocument(_item.Id, NoteRichTextBox.Document);
        if (!loaded)
        {
            NoteRichTextBox.Document.Blocks.Clear();
            if (!string.IsNullOrEmpty(_item.TextContent))
            {
                NoteRichTextBox.Document.Blocks.Add(new Paragraph(new Run(_item.TextContent)));
            }
        }

        ApplyTextNoteTheme(_item.BackgroundColor);
        SyncToolbarToSelection();
        _isInitializingText = false;

        if (focusEditor)
        {
            Dispatcher.BeginInvoke(() => NoteRichTextBox.Focus());
        }
    }

    private void ApplyTextNoteTheme(string? hexColor)
    {
        string colorCode = string.Equals(hexColor, "#FFFFFF", StringComparison.OrdinalIgnoreCase)
            ? "#FFFFFF"
            : "#18181B";
        _item.BackgroundColor = colorCode;

        bool isLight = string.Equals(colorCode, "#FFFFFF", StringComparison.OrdinalIgnoreCase);
        Color bg = isLight ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x18, 0x18, 0x1B);

        TextNoteContainer.Background = new SolidColorBrush(bg);
        Background = new SolidColorBrush(bg);

        Brush fg = isLight
            ? new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B))
            : new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF5));
        Brush subtleFg = isLight
            ? new SolidColorBrush(Color.FromArgb(0x88, 0x18, 0x18, 0x1B))
            : new SolidColorBrush(Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));
        Brush barBg = isLight
            ? new SolidColorBrush(Color.FromArgb(0x10, 0x00, 0x00, 0x00))
            : new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
        Brush borderBrush = isLight
            ? new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0x00, 0x00))
            : new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));

        NoteRichTextBox.Foreground = fg;
        NoteRichTextBox.CaretBrush = fg;
        TextDragLabel.Foreground = subtleFg;
        TextDragStrip.Background = barBg;
        FormatToolbar.Background = barBg;
        OuterBorder.BorderBrush = borderBrush;

        BoldBtn.Foreground = fg;
        ItalicBtn.Foreground = fg;
        UnderlineBtn.Foreground = fg;
        InsertImageBtn.Foreground = fg;
        ToggleThemeBtn.Foreground = fg;
    }

    public void SaveRichContentIfNeeded()
    {
        if (_item.IsTextNote && _richContentDirty)
        {
            _storage.SaveRichDocument(_item.Id, NoteRichTextBox.Document);
            _richContentDirty = false;
        }
    }

    public void SetImageFromFile(string filePath)
    {
        if (!StorageService.IsSupportedImageFile(filePath))
            return;

        if (_item.IsTextNote)
        {
            InsertInlineImageFromFile(filePath);
            return;
        }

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
        if (_item.IsTextNote)
        {
            InsertInlineBitmap(source);
            return;
        }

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

    private void InsertInlineImageFromFile(string filePath)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(filePath, UriKind.Absolute);
        bitmap.EndInit();
        bitmap.Freeze();

        InsertInlineBitmap(bitmap);
    }

    private void InsertInlineBitmap(BitmapSource bitmap)
    {
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double naturalWidth = bitmap.PixelWidth / scaleX;
        double maxInlineWidth = Math.Max(80, ActualWidth - 36);

        var img = new Image
        {
            Source = bitmap,
            Stretch = Stretch.Uniform,
            Width = Math.Min(naturalWidth, maxInlineWidth),
            Margin = new Thickness(0, 4, 0, 4)
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

        TextPointer caret = NoteRichTextBox.CaretPosition;
        new InlineUIContainer(img, caret);

        _richContentDirty = true;
        UpdatePlainTextPreview();
        _manager.RequestSave();
    }

    private void NoteRichTextBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_selectedImageAdorner is not null &&
            e.OriginalSource is DependencyObject sourceObj &&
            IsDescendantOf(sourceObj, _selectedImageAdorner))
        {
            return;
        }

        Image? hitImage = null;
        VisualTreeHelper.HitTest(
            NoteRichTextBox,
            null,
            result =>
            {
                if (result.VisualHit is Image img)
                {
                    hitImage = img;
                    return HitTestResultBehavior.Stop;
                }
                return HitTestResultBehavior.Continue;
            },
            new PointHitTestParameters(e.GetPosition(NoteRichTextBox)));

        if (hitImage is not null)
        {
            SelectInlineImage(hitImage);
            e.Handled = true;
            return;
        }

        ClearInlineImageSelection();
    }

    private static bool IsDescendantOf(DependencyObject child, DependencyObject parent)
    {
        DependencyObject? current = child;
        while (current is not null)
        {
            if (ReferenceEquals(current, parent))
                return true;

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }

    private void SelectInlineImage(Image img)
    {
        if (ReferenceEquals(_selectedInlineImage, img))
            return;

        ClearInlineImageSelection();
        _selectedInlineImage = img;

        AdornerLayer? layer = AdornerLayer.GetAdornerLayer(img);
        if (layer is not null)
        {
            _selectedImageAdorner = new InlineImageAdorner(
                img,
                onModified: () =>
                {
                    _richContentDirty = true;
                    _manager.RequestSave();
                },
                onCropRequested: OpenCropForInlineImage);
            layer.Add(_selectedImageAdorner);
        }
    }

    private void ClearInlineImageSelection()
    {
        if (_selectedInlineImage is not null && _selectedImageAdorner is not null)
        {
            AdornerLayer? layer = AdornerLayer.GetAdornerLayer(_selectedInlineImage);
            layer?.Remove(_selectedImageAdorner);
        }

        _selectedImageAdorner = null;
        _selectedInlineImage = null;
    }

    private void OpenCropForInlineImage(Image img)
    {
        if (img.Source is not BitmapSource sourceBitmap)
            return;

        var cropWin = new CropWindow(sourceBitmap)
        {
            Topmost = _item.AlwaysOnTop
        };
        if (cropWin.ShowDialog() == true && cropWin.CroppedResult is not null)
        {
            BitmapSource cropped = cropWin.CroppedResult;
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double maxInlineWidth = Math.Max(80, ActualWidth - 36);

            img.Source = cropped;
            img.Stretch = Stretch.Uniform;
            img.Width = Math.Min(cropped.PixelWidth / scaleX, maxInlineWidth);
            img.Height = double.NaN;

            ClearInlineImageSelection();
            _richContentDirty = true;
            _manager.RequestSave();
        }
    }

    private void OnRichTextPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(DataFormats.Bitmap) || System.Windows.Clipboard.ContainsImage())
        {
            BitmapSource? img = System.Windows.Clipboard.GetImage();
            if (img is not null)
            {
                e.CancelCommand();
                InsertInlineBitmap(img);
            }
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
        TextThemeMenuItem.Visibility = Visibility.Collapsed;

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
        double newW;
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
            newW = Math.Max(180, Width + e.HorizontalChange);
            newH = Math.Max(100, Height + e.VerticalChange);
        }

        Width = Math.Round(newW);
        Height = Math.Round(newH);
        SyncBoundsToItem();
        _manager.RequestSave();
    }

    private void NoteWindow_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_item.IsTextNote)
            return;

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
            if (_item.IsTextNote && NoteRichTextBox.IsKeyboardFocusWithin)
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
            e.Handled = true;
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
            _richContentDirty = true;
            _manager.RequestSave();
            _manager.NotifyNotesChanged();
        }
    }

    public string GetFullPlainText()
    {
        return new TextRange(NoteRichTextBox.Document.ContentStart, NoteRichTextBox.Document.ContentEnd).Text.Trim();
    }

    private void UpdatePlainTextPreview()
    {
        string text = GetFullPlainText();
        if (text.Length > 100)
            text = text[..100];
        _item.TextContent = text;
    }

    private void NoteRichTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializingText)
            return;

        _richContentDirty = true;
        UpdatePlainTextPreview();
        _manager.RequestSave();
    }

    private void NoteRichTextBox_SelectionChanged(object sender, RoutedEventArgs e)
    {
        SyncToolbarToSelection();
    }

    private void SyncToolbarToSelection()
    {
        _isSyncingToolbar = true;
        try
        {
            object fontObj = NoteRichTextBox.Selection.GetPropertyValue(TextElement.FontFamilyProperty);
            if (fontObj is FontFamily ff)
            {
                string match = FontOptions.FirstOrDefault(f => string.Equals(f, ff.Source, StringComparison.OrdinalIgnoreCase))
                    ?? FontOptions[0];
                FontFamilyCombo.SelectedItem = match;
            }

            object sizeObj = NoteRichTextBox.Selection.GetPropertyValue(TextElement.FontSizeProperty);
            if (sizeObj is double sz)
            {
                double closest = SizeOptions.OrderBy(s => Math.Abs(s - sz)).First();
                FontSizeCombo.SelectedItem = closest;
            }
        }
        finally
        {
            _isSyncingToolbar = false;
        }
    }

    private void FontFamilyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingToolbar || FontFamilyCombo.SelectedItem is not string fontName)
            return;

        var ff = new FontFamily(fontName);
        if (NoteRichTextBox.Selection.IsEmpty)
        {
            _item.FontFamily = fontName;
            NoteRichTextBox.FontFamily = ff;
        }
        NoteRichTextBox.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, ff);
        _richContentDirty = true;
        _manager.RequestSave();
        NoteRichTextBox.Focus();
    }

    private void FontSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncingToolbar || FontSizeCombo.SelectedItem is not double size)
            return;

        if (NoteRichTextBox.Selection.IsEmpty)
        {
            _item.FontSize = size;
            NoteRichTextBox.FontSize = size;
        }
        NoteRichTextBox.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, size);
        _richContentDirty = true;
        _manager.RequestSave();
        NoteRichTextBox.Focus();
    }

    private void NoteRichTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _manager.NotifyNotesChanged();
    }

    private void SwitchToTextNote_Click(object sender, RoutedEventArgs e)
    {
        ActivateTextNoteMode(focusEditor: true);
        _richContentDirty = true;
        _manager.RequestSave();
        _manager.NotifyNotesChanged();
    }

    private void InsertInlineImage_Click(object sender, RoutedEventArgs e) => PromptOpenImageFile();

    private void ToggleThemeBtn_Click(object sender, RoutedEventArgs e)
    {
        string next = string.Equals(_item.BackgroundColor, "#FFFFFF", StringComparison.OrdinalIgnoreCase)
            ? "#18181B"
            : "#FFFFFF";
        ApplyTextNoteTheme(next);
        _manager.RequestSave();
        NoteRichTextBox.Focus();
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

    private async void AiExtractMenuItem_Click(object sender, RoutedEventArgs e)
    {
        await _manager.AnalyzeNoteWithAiAsync(this);
    }

    private void NewFromClipboardMenuItem_Click(object sender, RoutedEventArgs e) => _manager.CreateNoteFromClipboard();

    private void CloseButton_Click(object sender, RoutedEventArgs e) => _manager.CloseNote(this);

    private void CloseMenuItem_Click(object sender, RoutedEventArgs e) => _manager.CloseNote(this);
}
