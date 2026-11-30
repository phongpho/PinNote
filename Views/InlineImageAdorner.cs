using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using Image = System.Windows.Controls.Image;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace PinNote.Views;

internal sealed class InlineImageAdorner : Adorner
{
    private readonly Image _targetImage;
    private readonly Action _onModified;
    private readonly Action<Image> _onCropRequested;
    private readonly VisualCollection _visuals;

    private readonly Thumb _bottomRightThumb;
    private readonly Thumb _rightThumb;
    private readonly Thumb _bottomThumb;
    private readonly Button _cropButton;

    private static readonly Pen SelectionPen = new(new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)), 1.5);

    public InlineImageAdorner(
        Image adornedImage,
        Action onModified,
        Action<Image> onCropRequested)
        : base(adornedImage)
    {
        _targetImage = adornedImage;
        _onModified = onModified;
        _onCropRequested = onCropRequested;
        _visuals = new VisualCollection(this);

        _bottomRightThumb = CreateResizeThumb(Cursors.SizeNWSE);
        _bottomRightThumb.DragDelta += (_, e) => ResizeImage(e.HorizontalChange, e.VerticalChange);

        _rightThumb = CreateResizeThumb(Cursors.SizeWE);
        _rightThumb.DragDelta += (_, e) => ResizeImage(e.HorizontalChange, 0);

        _bottomThumb = CreateResizeThumb(Cursors.SizeNS);
        _bottomThumb.DragDelta += (_, e) => ResizeImage(0, e.VerticalChange);

        _cropButton = new Button
        {
            Content = "✂ Cắt",
            FontSize = 11,
            Padding = new Thickness(6, 2, 6, 2),
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x18, 0x18, 0x1B)),
            Foreground = new SolidColorBrush(Colors.White),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand
        };
        _cropButton.Click += (_, e) =>
        {
            e.Handled = true;
            _onCropRequested(_targetImage);
        };

        _visuals.Add(_bottomRightThumb);
        _visuals.Add(_rightThumb);
        _visuals.Add(_bottomThumb);
        _visuals.Add(_cropButton);
    }

    protected override int VisualChildrenCount => _visuals.Count;

    protected override Visual GetVisualChild(int index) => _visuals[index];

    private static Thumb CreateResizeThumb(System.Windows.Input.Cursor cursor)
    {
        var thumb = new Thumb
        {
            Width = 10,
            Height = 10,
            Cursor = cursor
        };

        var factory = new FrameworkElementFactory(typeof(Border));
        factory.SetValue(Border.BackgroundProperty, new SolidColorBrush(Colors.White));
        factory.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB)));
        factory.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
        factory.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
        thumb.Template = new ControlTemplate(typeof(Thumb)) { VisualTree = factory };

        return thumb;
    }

    private void ResizeImage(double dx, double dy)
    {
        double currentW = double.IsNaN(_targetImage.Width) ? _targetImage.ActualWidth : _targetImage.Width;
        double currentH = double.IsNaN(_targetImage.Height) ? _targetImage.ActualHeight : _targetImage.Height;

        if (currentW <= 0) currentW = _targetImage.ActualWidth;
        if (currentH <= 0) currentH = _targetImage.ActualHeight;

        double newW = Math.Max(24, currentW + dx);
        double newH = Math.Max(24, currentH + dy);

        _targetImage.Stretch = Stretch.Fill;
        _targetImage.Width = Math.Round(newW);
        _targetImage.Height = Math.Round(newH);

        InvalidateArrange();
        _onModified();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var rect = new Rect(new Point(0, 0), AdornedElement.RenderSize);
        drawingContext.DrawRectangle(null, SelectionPen, rect);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double w = finalSize.Width;
        double h = finalSize.Height;

        _bottomRightThumb.Arrange(new Rect(w - 5, h - 5, 10, 10));
        _rightThumb.Arrange(new Rect(w - 5, (h / 2) - 5, 10, 10));
        _bottomThumb.Arrange(new Rect((w / 2) - 5, h - 5, 10, 10));

        _cropButton.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Size btnSize = _cropButton.DesiredSize;
        double btnX = Math.Max(2, w - btnSize.Width - 4);
        _cropButton.Arrange(new Rect(btnX, 4, btnSize.Width, btnSize.Height));

        return finalSize;
    }
}
