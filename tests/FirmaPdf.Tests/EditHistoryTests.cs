using FirmaPdf.Core;

namespace FirmaPdf.Tests;

public class EditHistoryTests
{
    private readonly EditHistory<string> _history = new("");

    [Fact]
    public void Steps_go_back_and_forward_in_order()
    {
        Record("a");
        Record("ab");

        Assert.True(_history.Undo());
        Assert.Equal("a", _history.Current);
        Assert.True(_history.Undo());
        Assert.Equal("", _history.Current);
        Assert.False(_history.Undo());

        Assert.True(_history.Redo());
        Assert.True(_history.Redo());
        Assert.Equal("ab", _history.Current);
        Assert.False(_history.Redo());
    }

    [Fact]
    public void A_new_change_drops_what_was_undone()
    {
        Record("a");
        _history.Undo();
        Record("b");

        Assert.False(_history.CanRedo);
        _history.Undo();
        Assert.Equal("", _history.Current);
    }

    [Fact]
    public void Quick_changes_of_one_group_are_a_single_step()
    {
        Record("H", "text", 0);
        Record("Ho", "text", 0.5);
        Record("Hola", "text", 1.2);
        Record("Hola mundo", "text", 5);
        Record("Hola mundo!", "other", 5.1);

        _history.Undo();
        Assert.Equal("Hola mundo", _history.Current);
        _history.Undo();
        Assert.Equal("Hola", _history.Current);
        _history.Undo();
        Assert.Equal("", _history.Current);
    }

    [Fact]
    public void A_change_after_undoing_starts_its_own_step()
    {
        Record("a", "text", 0);
        Record("b", "other", 0.1);
        _history.Undo();
        Record("c", "text", 0.2);

        _history.Undo();
        Assert.Equal("a", _history.Current);
    }

    [Fact]
    public void Reset_forgets_everything()
    {
        Record("a");
        _history.Reset("new");

        Assert.False(_history.CanUndo);
        Assert.Equal("new", _history.Current);
    }

    private void Record(string state, string? group = null, double seconds = 0) =>
        _history.Record(state, group, TimeSpan.FromSeconds(seconds));
}
