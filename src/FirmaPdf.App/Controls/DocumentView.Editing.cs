using Avalonia;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.App.Controls;

// What can be done with the selected item besides dragging it.
public sealed partial class DocumentView
{
    private const double PasteOffset = 14;

    private sealed record CopiedItem(Artwork Artwork, TextSpec? Text, RectD Area);

    private CopiedItem? _copied;

    /// <summary>Whether something was copied. It is kept when another document is opened.</summary>
    public bool CanPaste => _copied is not null && _layout is not null;

    public void CopySelected()
    {
        if (_selected is not { } item) return;
        _copied = new(item.Artwork, item.Text, item.Area);
        SelectionChanged?.Invoke();
    }

    public void CutSelected()
    {
        CopySelected();
        DeleteSelected();
    }

    /// <summary>Adds a copy and selects it.</summary>
    /// <param name="at">
    /// Where to centre it, in this control. Without it, the copy goes next to the original, or to the
    /// middle of the view if the original is on a part of the document that can't be seen.
    /// </param>
    public void Paste(Point? at = null)
    {
        if (!CanPaste) return;
        CancelPlacement();
        var (artwork, text, area) = _copied!;
        area = area with { X = area.X + PasteOffset, Y = area.Y + PasteOffset };
        if (at is null && !IsInView(area))
            at = Scroller.TranslatePoint(new Point(Scroller.Viewport.Width / 2, Scroller.Viewport.Height / 2), this);
        if (at is { } center)
            area = area with { X = center.X / Scale - area.Width / 2, Y = center.Y / Scale - area.Height / 2 };

        var item = AddItem(artwork, text, area);
        // The next copy goes next to this one, instead of hiding it.
        _copied = _copied! with { Area = item.Area };
        Select(item);
        OnItemsChanged();
    }

    /// <summary>Makes the selected item bigger or smaller around its centre.</summary>
    public void ScaleSelected(double factor)
    {
        if (_selected is not { } item) return;
        var width = Math.Max(MinItemWidth, item.Area.Width * factor);
        var height = width * item.Artwork.Height / item.Artwork.Width;
        var center = item.Area.Center;
        MoveTo(item, new(center.X - width / 2, center.Y - height / 2, width, height), "scale");
    }

    /// <summary>Moves the selected item some points.</summary>
    public void NudgeSelected(double dx, double dy)
    {
        if (_selected is not { } item) return;
        MoveTo(item, item.Area with { X = item.Area.X + dx, Y = item.Area.Y + dy }, "nudge");
    }

    private void MoveTo(PlacedItemView item, RectD area, string group)
    {
        item.Area = KeepInsidePage(area);
        SyncTextSize(item);
        item.Arrange(Scale);
        OnItemsChanged((group, item));
        SelectionChanged?.Invoke();
    }

    private bool IsInView(RectD area) =>
        area.Bottom * Scale > Scroller.Offset.Y && area.Y * Scale < Scroller.Offset.Y + Scroller.Viewport.Height;
}
