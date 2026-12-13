using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.App.Controls;

/// <summary>Surface to sign on with a mouse, a finger or a pressure-sensitive pen.</summary>
public sealed class InkPad : Control
{
    // The stroke as it was drawn, and what is shown: the same one or an improved copy.
    private sealed record PadStroke(InkStroke Drawn, InkStroke Shown, Geometry Shape);

    private readonly List<PadStroke> _strokes = [];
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

    /// <summary>How much the strokes are improved, from 0 to 1, or null to leave them as they were drawn.</summary>
    public double? Smoothing
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            for (var i = 0; i < _strokes.Count; i++) _strokes[i] = Show(_strokes[i].Drawn);
            Refresh();
        }
    }

    public Artwork? ToArtwork() => InkStroke.ToArtwork(_strokes.Select(s => s.Shown), Ink);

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
        foreach (var stroke in _strokes) context.DrawGeometry(brush, null, stroke.Shape);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed || _current is not null) return;
        e.Pointer.Capture(this);
        _current = new InkStroke(usesPressure: e.Pointer.Type == PointerType.Pen);
        _lastTime = e.Timestamp;
        AddPoint(point, _lastTime);
        _strokes.Add(Show(_current));
        Refresh();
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
        _strokes[^1] = Show(_current);
        Refresh();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        EndStroke();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        EndStroke();
    }

    private void AddPoint(PointerPoint point, double time) =>
        _current!.Add(new(point.Position.X, point.Position.Y, point.Properties.Pressure, time));

    private void EndStroke()
    {
        if (_current is not { } stroke) return;
        _current = null;
        _strokes[^1] = Show(stroke);
        Refresh();
    }

    // The line under the pointer is improved when it ends, so it doesn't move while drawing.
    private PadStroke Show(InkStroke drawn)
    {
        var shown = Smoothing is { } strength && drawn != _current ? drawn.Smoothed(strength) : drawn;
        var path = new VectorPath();
        shown.AppendTo(path);
        return new(drawn, shown, ArtworkView.ToGeometry(path));
    }

    private void Refresh()
    {
        InvalidateVisual();
        Changed?.Invoke();
    }
}
