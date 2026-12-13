namespace FirmaPdf.Core;

/// <summary>Undo and redo over whole states, which must be immutable.</summary>
public sealed class EditHistory<T>(T initial)
{
    private static readonly TimeSpan GroupTime = TimeSpan.FromSeconds(1);

    private readonly Stack<T> _undo = new();
    private readonly Stack<T> _redo = new();
    private object? _group;
    private TimeSpan _lastChange;

    public T Current { get; private set; } = initial;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Forgets everything and starts from a state, such as a newly opened document.</summary>
    public void Reset(T state)
    {
        _undo.Clear();
        _redo.Clear();
        _group = null;
        Current = state;
    }

    /// <summary>Adds a new state.</summary>
    /// <param name="state">The state after the change.</param>
    /// <param name="group">
    /// Changes in a row with the same group and little time between them are undone together, such as
    /// the letters of a word. Null never groups.
    /// </param>
    /// <param name="now">Any clock that only goes forward.</param>
    public void Record(T state, object? group, TimeSpan now)
    {
        var continues = group is not null && group.Equals(_group) && now - _lastChange < GroupTime;
        if (!continues) _undo.Push(Current);
        _redo.Clear();
        Current = state;
        _group = group;
        _lastChange = now;
    }

    /// <summary>Goes back one step. Returns false when there is nothing to undo.</summary>
    public bool Undo() => Step(_undo, _redo);

    /// <summary>Repeats the last undone step. Returns false when there is nothing to redo.</summary>
    public bool Redo() => Step(_redo, _undo);

    private bool Step(Stack<T> from, Stack<T> to)
    {
        if (!from.TryPop(out var state)) return false;
        to.Push(Current);
        Current = state;
        _group = null;
        return true;
    }
}
