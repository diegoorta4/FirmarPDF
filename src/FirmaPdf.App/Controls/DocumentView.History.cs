using FirmaPdf.Core;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.App.Controls;

// Undo and redo of everything done to the placed items.
public sealed partial class DocumentView
{
    private sealed record ItemState(PlacedItemView View, Artwork Artwork, TextSpec? Text, RectD Area);

    private readonly EditHistory<ItemState[]> _history = new([]);

    public bool CanUndo => _history.CanUndo;
    public bool CanRedo => _history.CanRedo;

    /// <summary>Takes back the last change, and selects the item it belongs to.</summary>
    public void Undo()
    {
        // A drag in progress counts as the last change.
        EndDrag();
        var before = _history.Current;
        if (_history.Undo()) Restore(before);
    }

    /// <summary>Repeats the last change that was undone.</summary>
    public void Redo()
    {
        EndDrag();
        var before = _history.Current;
        if (_history.Redo()) Restore(before);
    }

    // Changes in a row with the same group, such as typing or holding an arrow, are undone together.
    private void OnItemsChanged(object? group = null)
    {
        ItemState[] state = [.. _items.Select(i => new ItemState(i, i.Artwork, i.Text, i.Area))];
        if (state.SequenceEqual(_history.Current)) return;
        _history.Record(state, group, TimeSpan.FromMilliseconds(Environment.TickCount64));
        ItemsChanged?.Invoke();
    }

    private void Restore(ItemState[] before)
    {
        var state = _history.Current;
        Children.RemoveAll(_items);
        _items.Clear();
        foreach (var (view, artwork, text, area) in state)
        {
            (view.Artwork, view.Text, view.Area) = (artwork, text, area);
            view.Arrange(Scale);
            _items.Add(view);
        }
        // Over the pages and under whatever is being placed.
        Children.InsertRange(_pages.Count, _items);

        var changed = state.Except(before).ToList();
        if (changed.Count == 1 && !IsPlacing) Select(changed[0].View);
        else if (_selected is not null && !_items.Contains(_selected)) Select(null);
        ItemsChanged?.Invoke();
        // The panels also show the colour, font and size, which may have changed.
        SelectionChanged?.Invoke();
    }
}
