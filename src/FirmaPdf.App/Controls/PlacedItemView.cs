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
    private const double HandleSize = 14;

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
            Width = HandleSize,
            Height = HandleSize,
            Fill = new SolidColorBrush(Color.Parse("#0265DC")),
            Stroke = Brushes.White,
            StrokeThickness = 2,
            Cursor = new Cursor(StandardCursorType.BottomRightCorner),
        };
        DeleteButton = new Button
        {
            Content = "✕",
            FontSize = 11,
            Width = 22,
            Height = 22,
            Padding = default,
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(Color.Parse("#D7373F")),
            Foreground = Brushes.White,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        Localizer.Bind(DeleteButton, ToolTip.TipProperty, "DeleteKey");
        Children.AddRange([_art, _frame, ResizeHandle, DeleteButton]);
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
        SetLeft(ResizeHandle, w - 3);
        SetTop(ResizeHandle, h - 3);
        SetLeft(DeleteButton, w - 3);
        SetTop(DeleteButton, -19);
    }
}
