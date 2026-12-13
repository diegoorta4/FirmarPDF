using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.App.Controls;

/// <summary>Surface to sign on with a mouse, a finger or a pressure-sensitive pen.</summary>
public sealed class InkPad : Control
{
    private readonly List<(InkStroke Stroke, Geometry? Shape)> _strokes = [];
    private InkStroke? _current;
    private double _lastTime;

    public InkPad()
    {
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public event Action? Changed;

    public bool IsBlank => _strokes.Count == 0;

    public InkColor Ink
    {
        get;
        set
        {
            field = value;
            InvalidateVisual();
        }
    } = InkColor.Blue;

    public Artwork? ToArtwork() => InkStroke.ToArtwork(_strokes.Select(s => s.Stroke), Ink);

    public void Clear()
    {
        _strokes.Clear();
        Refresh();
    }

    public void UndoStroke()
    {
        if (_strokes.Count > 0) _strokes.RemoveAt(_strokes.Count - 1);
        Refresh();
    }

    public override void Render(DrawingContext context)
    {
        // Without a fill the empty areas would not receive the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        var brush = new SolidColorBrush(Color.FromRgb(Ink.R, Ink.G, Ink.B));
        foreach (var (_, shape) in _strokes)
            if (shape is not null) context.DrawGeometry(brush, null, shape);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed || _current is not null) return;
        e.Pointer.Capture(this);
        _current = new InkStroke(usesPressure: e.Pointer.Type == PointerType.Pen);
        _strokes.Add((_current, null));
        _lastTime = e.Timestamp;
        AddPoint(point, _lastTime);
        UpdateCurrent();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_current is null) return;
        // One event can carry several readings; spread them over the time since the last event.
        var points = e.GetIntermediatePoints(this);
        for (var i = 0; i < points.Count; i++)
            AddPoint(points[i], _lastTime + (e.Timestamp - _lastTime) * (i + 1) / points.Count);
        _lastTime = e.Timestamp;
        UpdateCurrent();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        _current = null;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _current = null;
    }

    private void AddPoint(PointerPoint point, double time) =>
        _current!.Add(new(point.Position.X, point.Position.Y, point.Properties.Pressure, time));

    private void UpdateCurrent()
    {
        var path = new VectorPath();
        _current!.AppendTo(path);
        _strokes[^1] = (_current, ArtworkView.ToGeometry(path));
        Refresh();
    }

    private void Refresh()
    {
        InvalidateVisual();
        Changed?.Invoke();
    }
}
