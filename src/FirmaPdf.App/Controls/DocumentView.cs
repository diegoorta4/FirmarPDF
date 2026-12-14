using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Pdf;

namespace FirmaPdf.App.Controls;

/// <summary>
/// The open document: every page in one column, with the placed items on top. Items share one
/// surface, so they can be dragged freely from one page to another.
/// </summary>
public sealed partial class DocumentView : Canvas
{
    private const double PageGap = 18;
    private const double MinItemWidth = 5;
    private const double ScrollMargin = 36;
    private const double MinZoom = 0.1;
    private const double MaxZoom = 4;
    // Phones have less memory.
    private static readonly int MaxPixelWidth = Device.IsAndroid ? 2500 : 4000;

    private sealed class PageSlot
    {
        public required Image Image { get; init; }
        public int PixelWidth { get; set; }
    }

    private sealed record Placement(Artwork Artwork, double Width, bool Repeat, TextSpec? Text, PlacedItemView Ghost);

    private readonly List<PageSlot> _pages = [];
    private readonly List<PlacedItemView> _items = [];
    private readonly DispatcherTimer _autoScroll = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private PageLayout? _layout;
    private byte[]? _pdf;
    private Placement? _placement;
    private PlacedItemView? _selected;
    private PlacedItemView? _dragged;
    private bool _resizing;
    private bool _zooming;
    private RectD _areaBeforeDrag;
    private Point _grab;
    private Point _pointerInScroller;

    public DocumentView()
    {
        Background = Brushes.Transparent;
        Focusable = true;
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        _autoScroll.Tick += (_, _) => AutoScroll();
        // Tunnel: while placing something, a click must not grab the item underneath.
        AddHandler(PointerPressedEvent, OnPlacementClick, RoutingStrategies.Tunnel);
        AddHandler(TappedEvent, OnTapped);
    }

    /// <summary>The scroll area around the document. It must be set before loading a file.</summary>
    public ScrollViewer Scroller
    {
        get;
        set
        {
            field = value;
            field.ScrollChanged += (_, _) => RenderVisiblePages();
        }
    } = null!;

    /// <summary>1 shows the document at its real size.</summary>
    public double Zoom { get; private set; } = 1;

    public bool IsPlacing => _placement is not null;
    public bool HasItems => _items.Count > 0;
    public PlacedItemView? SelectedItem => _selected;

    /// <summary>Raised when an item is added, changed or removed, and when a document is loaded.</summary>
    public event Action? ItemsChanged;

    /// <summary>Raised when another item, or none, is selected, and when the selected text changes size.</summary>
    public event Action? SelectionChanged;

    public event Action? PlacementEnded;
    /// <summary>Raised with the page number and the reason.</summary>
    public event Action<int, string>? RenderFailed;

    // PDF points are 1/72 inch and Avalonia's units 1/96.
    private double Scale => Zoom * 96 / 72;

    public void Load(byte[] pdf, IReadOnlyList<SizeD> sizes)
    {
        CancelPlacement();
        EndDrag();
        Select(null);
        _items.Clear();
        _pages.Clear();
        Children.Clear();
        _pdf = pdf;
        _layout = new PageLayout(sizes, PageGap);
        foreach (var _ in sizes)
        {
            var image = new Image { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            _pages.Add(new PageSlot { Image = image });
            Children.Add(new Border { Background = Brushes.White, Child = image, IsHitTestVisible = false });
        }
        _history.Reset([]);
        ItemsChanged?.Invoke();
        ArrangeAll();
        Scroller.Offset = default;
        Dispatcher.UIThread.Post(RenderVisiblePages, DispatcherPriority.Background);
    }

    /// <summary>Changes the zoom without moving one point of the view.</summary>
    /// <param name="zoom">The new zoom; 1 is the real size.</param>
    /// <param name="anchor">The point of the view that stays still. Its centre, if it is not given.</param>
    /// <param name="isFinal">False while two fingers are changing it: the pages are drawn again at the end.</param>
    public void SetZoom(double zoom, Point? anchor = null, bool isFinal = true)
    {
        _zooming = !isFinal;
        if (_layout is null) return;
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (Math.Abs(zoom - Zoom) >= 0.001)
        {
            var still = anchor ?? new Point(Scroller.Viewport.Width / 2, Scroller.Viewport.Height / 2);
            var offset = (Scroller.Offset + still) * (zoom / Zoom) - still;
            Zoom = zoom;
            ArrangeAll();
            Scroller.UpdateLayout();
            Scroller.Offset = new Vector(Math.Max(0, offset.X), Math.Max(0, offset.Y));
        }
        RenderVisiblePages();
    }

    /// <summary>Makes the pages as wide as the view, without moving what is at the top.</summary>
    public void FitWidth()
    {
        if (_layout is null || Scroller.Viewport.Width <= 0) return;
        SetZoom(Math.Min(1.5, Scroller.Viewport.Width / (_layout.Size.Width * 96 / 72)), anchor: default(Point));
    }

    /// <summary>The items and the page each one is on.</summary>
    public IReadOnlyList<PlacedArtwork> GetPlacedItems() =>
        [.. _items.Select(item =>
        {
            var (page, bounds) = _layout!.Snap(item.Area);
            return new PlacedArtwork(page, bounds, item.Artwork);
        })];

    /// <summary>Makes the artwork follow the pointer until a click leaves it on the document.</summary>
    /// <param name="artwork">What to place.</param>
    /// <param name="width">Width in points.</param>
    /// <param name="repeat">Keep placing copies until it is cancelled.</param>
    /// <param name="text">For text, what can be edited later.</param>
    public void BeginPlacement(Artwork artwork, double width, bool repeat, TextSpec? text = null)
    {
        CancelPlacement();
        if (_layout is null) return;
        Select(null);
        var ghost = new PlacedItemView(artwork) { Opacity = 0.6, IsHitTestVisible = false, IsVisible = false };
        _placement = new(artwork, width, repeat, text, ghost);
        Children.Add(ghost);
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public void CancelPlacement()
    {
        if (_placement is null) return;
        Children.Remove(_placement.Ghost);
        _placement = null;
        Cursor = Cursor.Default;
        PlacementEnded?.Invoke();
    }

    public void ClearSelection() => Select(null);

    /// <summary>Gives the selected item another colour.</summary>
    public void RecolorSelected(InkColor ink)
    {
        if (_selected is null) return;
        _selected.Artwork = _selected.Artwork.WithInk(ink);
        if (_selected.Text is not null) _selected.Text = _selected.Text with { Ink = ink };
        OnItemsChanged(("color", _selected));
    }

    /// <summary>Rewrites the selected text. Blank text is ignored, so it never vanishes while typing.</summary>
    public void UpdateSelectedText(TextSpec text)
    {
        if (_selected is not { Text: not null } item || TextOutliner.CreateLine(text) is not { } art) return;
        var scale = text.Size / TextOutliner.FontSize;
        item.Artwork = art;
        item.Text = text;
        item.Area = KeepInsidePage(item.Area with { Width = art.Width * scale, Height = art.Height * scale });
        SyncTextSize(item);
        item.Arrange(Scale);
        OnItemsChanged(("text", item));
    }

    public void DeleteSelected()
    {
        if (_selected is not null) Remove(_selected);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        // A finger may be starting to scroll: OnTapped decides when it is lifted.
        if (IsFinger(e.Pointer)) return;
        Focus();
        Select(null);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_placement is null || IsFinger(e.Pointer)) return;
        var ghost = _placement.Ghost;
        ghost.Area = AreaAround(e.GetPosition(this), _placement);
        ghost.Arrange(Scale);
        ghost.IsVisible = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_placement is not null) _placement.Ghost.IsVisible = false;
    }

    private void OnPlacementClick(object? sender, PointerPressedEventArgs e)
    {
        if (IsFinger(e.Pointer) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (_placement is null) return;
        e.Handled = true;
        PlaceAt(e.GetPosition(this), _placement);
    }

    private void OnTapped(object? sender, TappedEventArgs e)
    {
        if (!IsFinger(e.Pointer)) return;
        Focus();
        if (_placement is { } placement)
        {
            PlaceAt(e.GetPosition(this), placement);
            return;
        }
        var item = (e.Source as Visual)?.FindAncestorOfType<PlacedItemView>(includeSelf: true);
        // The tap on a delete button arrives when its item is already gone.
        if (item is null || _items.Contains(item)) Select(item);
    }

    private static bool IsFinger(IPointer pointer) => pointer.Type == PointerType.Touch;

    private void PlaceAt(Point position, Placement placement)
    {
        Focus();
        var item = AddItem(placement.Artwork, placement.Text, AreaAround(position, placement));
        if (!placement.Repeat)
        {
            CancelPlacement();
            Select(item);
        }
        OnItemsChanged();
    }

    private PlacedItemView AddItem(Artwork artwork, TextSpec? text, RectD area)
    {
        var item = new PlacedItemView(artwork) { Area = KeepInsidePage(area), Text = text };
        SyncTextSize(item);
        item.PointerPressed += OnItemPressed;
        item.PointerMoved += OnItemMoved;
        item.PointerReleased += (_, _) => EndDrag();
        item.PointerCaptureLost += (_, _) => EndDrag();
        item.DeleteButton.Click += (_, _) => Remove(item);
        _items.Add(item);
        Children.Add(item);
        item.Arrange(Scale);
        return item;
    }

    private RectD AreaAround(Point pointer, Placement placement)
    {
        var height = placement.Width * placement.Artwork.Height / placement.Artwork.Width;
        return new(pointer.X / Scale - placement.Width / 2, pointer.Y / Scale - height / 2, placement.Width, height);
    }

    private RectD KeepInsidePage(RectD area)
    {
        var (index, bounds) = _layout!.Snap(area);
        var page = _layout.Pages[index];
        return bounds with { X = bounds.X + page.X, Y = bounds.Y + page.Y };
    }

    // Resizing with the mouse, or not fitting on the page, changes the size of the letters.
    private static void SyncTextSize(PlacedItemView item)
    {
        if (item.Text is null) return;
        item.Text = item.Text with { Size = Math.Round(item.Area.Width / item.Artwork.Width * TextOutliner.FontSize, 1) };
    }

    private void Select(PlacedItemView? item)
    {
        if (_selected == item) return;
        if (_selected is not null) _selected.IsSelected = false;
        _selected = item;
        if (item is not null) item.IsSelected = true;
        SelectionChanged?.Invoke();
    }

    private void Remove(PlacedItemView item)
    {
        EndDrag();
        if (_selected == item) Select(null);
        _items.Remove(item);
        Children.Remove(item);
        OnItemsChanged();
    }

    private void OnItemPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not PlacedItemView item) return;
        if (IsFinger(e.Pointer))
        {
            // An item that is not selected lets the finger scroll, so nothing moves by accident.
            if (item != _selected || _placement is not null) return;
            e.PreventGestureRecognition();
        }
        e.Handled = true;
        Focus();
        Select(item);
        // The right button only selects: its menu comes next.
        if (!e.GetCurrentPoint(item).Properties.IsLeftButtonPressed) return;
        _areaBeforeDrag = item.Area;
        _dragged = item;
        _resizing = ReferenceEquals(e.Source, item.ResizeHandle);
        var corner = _resizing
            ? new Point(item.Area.Right * Scale, item.Area.Bottom * Scale)
            : new Point(item.Area.X * Scale, item.Area.Y * Scale);
        _grab = e.GetPosition(this) - corner;
        _pointerInScroller = e.GetPosition(Scroller);
        e.Pointer.Capture(item);
        _autoScroll.Start();
    }

    private void OnItemMoved(object? sender, PointerEventArgs e)
    {
        if (_dragged is null) return;
        e.Handled = true;
        _pointerInScroller = e.GetPosition(Scroller);
        DragTo(e.GetPosition(this));
    }

    private void DragTo(Point pointer)
    {
        if (_dragged is not { } item) return;
        var x = (pointer.X - _grab.X) / Scale;
        var y = (pointer.Y - _grab.Y) / Scale;
        if (_resizing)
        {
            // Follows whichever direction was dragged further and keeps the proportions.
            var ratio = item.Artwork.Height / item.Artwork.Width;
            var width = Math.Max(MinItemWidth, Math.Max(x - item.Area.X, (y - item.Area.Y) / ratio));
            item.Area = item.Area with { Width = width, Height = width * ratio };
        }
        else
        {
            item.Area = item.Area with { X = x, Y = y };
        }
        item.Arrange(Scale);
    }

    private void EndDrag()
    {
        _autoScroll.Stop();
        if (_dragged is not { } item) return;
        _dragged = null;
        // A click without moving is only a selection, not a change to save.
        if (item.Area == _areaBeforeDrag) return;
        item.Area = KeepInsidePage(item.Area);
        SyncTextSize(item);
        item.Arrange(Scale);
        OnItemsChanged();
        SelectionChanged?.Invoke();
    }

    // Lets an item reach pages that are out of view while it is being dragged.
    private void AutoScroll()
    {
        if (_dragged is null) return;
        var y = _pointerInScroller.Y;
        var step = y < ScrollMargin ? (y - ScrollMargin) / 2
            : y > Scroller.Viewport.Height - ScrollMargin ? (y - Scroller.Viewport.Height + ScrollMargin) / 2
            : 0;
        if (step == 0) return;
        var limit = Math.Max(0, Scroller.Extent.Height - Scroller.Viewport.Height);
        Scroller.Offset = Scroller.Offset.WithY(Math.Clamp(Scroller.Offset.Y + Math.Clamp(step, -30, 30), 0, limit));
        if (Scroller.TranslatePoint(_pointerInScroller, this) is { } pointer) DragTo(pointer);
    }

    private void ArrangeAll()
    {
        if (_layout is null) return;
        Width = _layout.Size.Width * Scale;
        Height = _layout.Size.Height * Scale;
        for (var i = 0; i < _pages.Count; i++)
        {
            var area = _layout.Pages[i];
            var page = (Border)_pages[i].Image.Parent!;
            SetLeft(page, area.X * Scale);
            SetTop(page, area.Y * Scale);
            page.Width = area.Width * Scale;
            page.Height = area.Height * Scale;
        }
        foreach (var item in _items) item.Arrange(Scale);
    }

    // Only the pages near the view are kept in memory, so long documents stay light.
    private void RenderVisiblePages()
    {
        if (_layout is null || _zooming) return;
        var view = Math.Max(200, Scroller.Viewport.Height);
        var top = Scroller.Offset.Y;
        for (var i = 0; i < _pages.Count; i++)
        {
            var area = _layout.Pages[i];
            var distance = Math.Max(0, Math.Max(area.Y * Scale - (top + view), top - area.Bottom * Scale));
            if (distance < view / 2)
            {
                RenderPage(i);
            }
            else if (distance > view * 3)
            {
                _pages[i].Image.Source = null;
                _pages[i].PixelWidth = 0;
            }
        }
    }

    private async void RenderPage(int index)
    {
        var pdf = _pdf!;
        var slot = _pages[index];
        var density = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var pixelWidth = Math.Clamp((int)Math.Round(_layout!.Pages[index].Width * Scale * density), 1, MaxPixelWidth);
        if (slot.PixelWidth == pixelWidth) return;
        slot.PixelWidth = pixelWidth;
        try
        {
            var page = await Task.Run(() => PdfPageRenderer.Render(pdf, index, pixelWidth));
            // The zoom or the document may have changed meanwhile.
            if (pdf != _pdf || slot.PixelWidth != pixelWidth) return;
            slot.Image.Source = ToBitmap(page);
        }
        catch (Exception e)
        {
            if (pdf == _pdf) RenderFailed?.Invoke(index + 1, e.Message);
        }
    }

    private static Bitmap ToBitmap(RenderedPage page)
    {
        var handle = GCHandle.Alloc(page.Pixels, GCHandleType.Pinned);
        try
        {
            return new Bitmap(
                PixelFormat.Bgra8888, AlphaFormat.Premul, handle.AddrOfPinnedObject(),
                new PixelSize(page.Width, page.Height), new Vector(96, 96), page.Stride);
        }
        finally
        {
            handle.Free();
        }
    }
}
