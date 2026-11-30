using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace PinNote.Views;

public partial class CropWindow : Window
{
    private readonly BitmapSource _source;
    private Point _startPoint;
    private bool _isDragging;
    private Rect _selectedVisualRect;

    public BitmapSource? CroppedResult { get; private set; }

    public CropWindow(BitmapSource source)
    {
        InitializeComponent();

        _source = source;
        PreviewImage.Source = _source;

        PreviewImage.SizeChanged += (_, _) =>
        {
            OverlayCanvas.Width = PreviewImage.ActualWidth;
            OverlayCanvas.Height = PreviewImage.ActualHeight;
            UpdateMask();
        };

        PreviewKeyDown += CropWindow_PreviewKeyDown;
    }

    private void CropWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
        else if (e.Key == Key.Enter && ApplyButton.IsEnabled)
        {
            ApplyCrop();
        }
    }

    private void OverlayCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _startPoint = ClampToCanvas(e.GetPosition(OverlayCanvas));
        _isDragging = true;
        _selectedVisualRect = new Rect(_startPoint, new Size(0, 0));

        SelectionBox.Visibility = Visibility.Visible;
        UpdateSelectionVisual();
        OverlayCanvas.CaptureMouse();
    }

    private void OverlayCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragging)
            return;

        Point current = ClampToCanvas(e.GetPosition(OverlayCanvas));
        double x = Math.Min(_startPoint.X, current.X);
        double y = Math.Min(_startPoint.Y, current.Y);
        double w = Math.Abs(current.X - _startPoint.X);
        double h = Math.Abs(current.Y - _startPoint.Y);

        _selectedVisualRect = new Rect(x, y, w, h);
        UpdateSelectionVisual();
    }

    private void OverlayCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
            return;

        _isDragging = false;
        OverlayCanvas.ReleaseMouseCapture();
        UpdateSelectionVisual();
    }

    private Point ClampToCanvas(Point p)
    {
        double x = Math.Clamp(p.X, 0, OverlayCanvas.ActualWidth);
        double y = Math.Clamp(p.Y, 0, OverlayCanvas.ActualHeight);
        return new Point(x, y);
    }

    private void UpdateSelectionVisual()
    {
        Canvas.SetLeft(SelectionBox, _selectedVisualRect.X);
        Canvas.SetTop(SelectionBox, _selectedVisualRect.Y);
        SelectionBox.Width = _selectedVisualRect.Width;
        SelectionBox.Height = _selectedVisualRect.Height;

        UpdateMask();

        Int32Rect px = GetPixelCropRect();
        bool valid = px.Width >= 4 && px.Height >= 4;
        ApplyButton.IsEnabled = valid;
        CropInfoText.Text = valid
            ? $"Vùng chọn: {px.Width} × {px.Height} px"
            : "Chưa chọn vùng cắt";
    }

    private void UpdateMask()
    {
        double w = OverlayCanvas.ActualWidth;
        double h = OverlayCanvas.ActualHeight;
        if (w <= 0 || h <= 0)
            return;

        var outer = new RectangleGeometry(new Rect(0, 0, w, h));
        if (_selectedVisualRect.Width > 0 && _selectedVisualRect.Height > 0)
        {
            var inner = new RectangleGeometry(_selectedVisualRect);
            DimMask.Data = new CombinedGeometry(GeometryCombineMode.Exclude, outer, inner);
        }
        else
        {
            DimMask.Data = null;
        }
    }

    private Int32Rect GetPixelCropRect()
    {
        if (PreviewImage.ActualWidth <= 0 || PreviewImage.ActualHeight <= 0)
            return Int32Rect.Empty;

        double scaleX = _source.PixelWidth / PreviewImage.ActualWidth;
        double scaleY = _source.PixelHeight / PreviewImage.ActualHeight;

        int x = Math.Clamp((int)Math.Round(_selectedVisualRect.X * scaleX), 0, _source.PixelWidth - 1);
        int y = Math.Clamp((int)Math.Round(_selectedVisualRect.Y * scaleY), 0, _source.PixelHeight - 1);
        int w = Math.Clamp((int)Math.Round(_selectedVisualRect.Width * scaleX), 0, _source.PixelWidth - x);
        int h = Math.Clamp((int)Math.Round(_selectedVisualRect.Height * scaleY), 0, _source.PixelHeight - y);

        return new Int32Rect(x, y, w, h);
    }

    private void ApplyCrop()
    {
        Int32Rect rect = GetPixelCropRect();
        if (rect.Width < 4 || rect.Height < 4)
            return;

        var cropped = new CroppedBitmap(_source, rect);
        cropped.Freeze();
        CroppedResult = cropped;
        DialogResult = true;
        Close();
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => ApplyCrop();

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
