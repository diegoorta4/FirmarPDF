using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Media;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.App.Controls;

/// <summary>An artwork on the document, with its frame, resize handle and delete button.</summary>
public sealed class PlacedItemView : Canvas
{
    // Fingers need more room than the mouse.
    private readonly double _handleSize = Device.IsTouch ? 26 : 14;
    private readonly double _deleteSize = Device.IsTouch ? 32 : 22;
    private readonly double _reach = Device.IsTouch ? 14 : 0;
    private readonly Border _touchArea = new() { Background = Brushes.Transparent };

    private readonly ArtworkView _art;
    private readonly Rectangle _frame = new()
    {
        Stroke = new SolidColorBrush(Color.Parse("#0265DC")),
        StrokeThickness = 1,
        StrokeDashArray = [4, 3],
        IsHitTestVisible = false,
    };

    public PlacedItemView(Artwork artwork)
    {
        Background = Brushes.Transparent;
        Cursor = new Cursor(StandardCursorType.SizeAll);
        _art = new ArtworkView { IsHitTestVisible = false };
        Artwork = artwork;
        ResizeHandle = new Ellipse
        {
            Width = _handleSize,
            Height = _handleSize,
            Fill = new SolidColorBrush(Color.Parse("#0265DC")),
            Stroke = Brushes.White,
            StrokeThickness = 2,
            Cursor = new Cursor(StandardCursorType.BottomRightCorner),
        };
        DeleteButton = new Button
        {
            Content = "✕",
            FontSize = _deleteSize / 2,
            Width = _deleteSize,
            Height = _deleteSize,
            Padding = default,
            CornerRadius = new CornerRadius(_deleteSize / 2),
            Background = new SolidColorBrush(Color.Parse("#D7373F")),
            Foreground = Brushes.White,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        Localizer.Bind(DeleteButton, ToolTip.TipProperty, "DeleteKey");
        Children.AddRange([_touchArea, _art, _frame, ResizeHandle, DeleteButton]);
        IsSelected = false;
    }

    public Artwork Artwork
    {
        get;
        set
        {
            field = value;
            _art.Artwork = value;
        }
    }

    /// <summary>What the text says and how it looks, or null for anything that is not text.</summary>
    public TextSpec? Text { get; set; }

    public Ellipse ResizeHandle { get; }
    public Button DeleteButton { get; }

    /// <summary>Position in points within the whole column of pages.</summary>
    public RectD Area { get; set; }

    public bool IsSelected
    {
        get;
        set
        {
            field = value;
            _frame.IsVisible = ResizeHandle.IsVisible = DeleteButton.IsVisible = value;
            ZIndex = value ? 2 : 1;
        }
    }

    /// <summary>Moves the control to its area, with <paramref name="scale"/> pixels per point.</summary>
    public void Arrange(double scale)
    {
        double w = Area.Width * scale, h = Area.Height * scale;
        SetLeft(this, Area.X * scale);
        SetTop(this, Area.Y * scale);
        Width = _art.Width = _frame.Width = w;
        Height = _art.Height = _frame.Height = h;
        SetLeft(_touchArea, -_reach);
        SetTop(_touchArea, -_reach);
        _touchArea.Width = w + _reach * 2;
        _touchArea.Height = h + _reach * 2;

        // On a phone the page is as wide as the screen: at its edge the buttons go inside to be seen.
        var edge = Device.IsTouch && Parent is Control document ? document.Width - Area.X * scale : double.PositiveInfinity;
        SetLeft(ResizeHandle, Math.Min(w - 3, edge - _handleSize));
        SetTop(ResizeHandle, h - 3);
        SetLeft(DeleteButton, Math.Min(w - 3, edge - _deleteSize));
        SetTop(DeleteButton, Math.Min(3, h - 3) - _deleteSize);
    }
}
