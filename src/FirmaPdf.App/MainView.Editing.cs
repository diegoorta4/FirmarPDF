using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace FirmaPdf.App;

// The selection arrow, and the buttons, menu and keys that act on the selected item.
public sealed partial class MainView
{
    private const double SizeStep = 1.1;
    private const string ArrowIcon = "M3 1L13.5 10.2L8.9 10.6L11.4 15L9.3 16L6.9 11.5L3 14.4Z";
    private const string CopyIcon = "M2 1H11V3H4V11H2Z M6 5H14V15H6Z";
    private const string CutIcon = "F0M3 1L8 7L13 1H15L9.2 8.6L10.3 10A3 3 0 1 1 9 11.4L8 10.1L7 11.4A3 3 0 1 1 5.7 10L6.8 8.6L1 1Z M4 11.6A1.3 1.3 0 1 0 4.1 11.6Z M12 11.6A1.3 1.3 0 1 0 12.1 11.6Z";
    private const string PasteIcon = "F0M2 2H5V1H11V2H14V15H2Z M4 6V13H12V6Z";
    private const string SmallerIcon = "M2 7H14V9H2Z";
    private const string BiggerIcon = "M7 2H9V7H14V9H9V14H7V9H2V7H7Z";
    private const string DeleteIcon = "M6 1H10V2H14V4H2V2H6Z M3 5H13L12 15H4Z";

    private const string UndoIcon = "M6 2V5H10A4.5 4.5 0 0 1 10 14H4V12H10A2.5 2.5 0 0 0 10 7H6V10L1 6Z";
    private const string RedoIcon = "M10 2V5H6A4.5 4.5 0 0 0 6 14H12V12H6A2.5 2.5 0 0 1 6 7H10V10L15 6Z";

    private readonly List<(InputElement Control, Func<bool> IsAvailable)> _editCommands = [];
    private Button _selectTool = null!;
    private Point? _menuPosition;

    /// <summary>Entries of the right-click menu.</summary>
    internal IEnumerable<MenuItem> ContextItems { get; private set; } = [];

    private void SetUpEditing()
    {
        var menu = new MenuFlyout();
        ContextItems = menu.Items.OfType<MenuItem>();
        AddCommand("Copy", CopyIcon, Document.CopySelected);
        AddCommand("Cut", CutIcon, Document.CutSelected);
        AddCommand("Paste", PasteIcon, () => Document.Paste(), () => Document.Paste(_menuPosition), () => Document.CanPaste);
        AddCommand("Smaller", SmallerIcon, () => Document.ScaleSelected(1 / SizeStep));
        AddCommand("Bigger", BiggerIcon, () => Document.ScaleSelected(SizeStep));
        AddCommand("DeleteKey", DeleteIcon, Document.DeleteSelected);
        AddButton(HistoryBar, "Undo", UndoIcon, Document.Undo, () => Document.CanUndo);
        AddButton(HistoryBar, "Redo", RedoIcon, Document.Redo, () => Document.CanRedo);

        Document.SelectionChanged += UpdateEditCommands;
        Document.ItemsChanged += UpdateEditCommands;
        Document.AddHandler(ContextRequestedEvent, (_, e) =>
        {
            if (Document.SelectedItem is null && !Document.CanPaste) return;
            _menuPosition = e.TryGetPosition(Document, out var position) ? position : null;
            menu.ShowAt(Document, showAtPointer: true);
            e.Handled = true;
        });
        UpdateEditCommands();

        void AddCommand(string key, string icon, Action action, Action? fromMenu = null, Func<bool>? isAvailable = null)
        {
            isAvailable ??= () => Document.SelectedItem is not null;
            AddButton(EditBar, key, icon, action, isAvailable);

            var item = new MenuItem { Icon = Icon(icon) };
            Localizer.Bind(item, MenuItem.HeaderProperty, key);
            item.Click += (_, _) => (fromMenu ?? action)();
            menu.Items.Add(item);

            _editCommands.Add((item, isAvailable));
        }

        void AddButton(Panel bar, string key, string icon, Action action, Func<bool> isAvailable)
        {
            // Not focusable, so the keyboard keeps acting on the document.
            var button = new Button { Content = Icon(icon), Classes = { "tool" }, Focusable = false };
            Localizer.Bind(button, ToolTip.TipProperty, key);
            button.Click += (_, _) => action();
            bar.Children.Add(button);
            _editCommands.Add((button, isAvailable));
        }
    }

    private static PathIcon Icon(string data) => new() { Data = Geometry.Parse(data), Width = 15, Height = 15 };

    private void UpdateEditCommands()
    {
        foreach (var (control, isAvailable) in _editCommands) control.IsEnabled = isAvailable();
    }

    private void UseSelectTool()
    {
        Document.CancelPlacement();
        if (Document.SelectedItem is null) TextPanel.IsVisible = false;
        UpdateInkPanel();
        Activate(_selectTool);
        ShowStatus("SelectHint");
        Document.Focus();
    }

    /// <summary>Runs the editing command of a key. Never called while typing.</summary>
    private bool EditWithKey(Key key, KeyModifiers modifiers)
    {
        var step = modifiers == KeyModifiers.Shift ? 10 : 1;
        Action? action = (key, modifiers) switch
        {
            (Key.C, KeyModifiers.Control) => Document.CopySelected,
            (Key.X, KeyModifiers.Control) => Document.CutSelected,
            (Key.V, KeyModifiers.Control) => () => Document.Paste(),
            (Key.Z, KeyModifiers.Control) => Document.Undo,
            (Key.Y, KeyModifiers.Control) or (Key.Z, KeyModifiers.Control | KeyModifiers.Shift) => Document.Redo,
            (Key.Delete, KeyModifiers.None) => Document.DeleteSelected,
            (Key.OemPlus or Key.Add, KeyModifiers.None) => () => Document.ScaleSelected(SizeStep),
            (Key.OemMinus or Key.Subtract, KeyModifiers.None) => () => Document.ScaleSelected(1 / SizeStep),
            (Key.Left, KeyModifiers.None or KeyModifiers.Shift) when CanNudge() => () => Document.NudgeSelected(-step, 0),
            (Key.Right, KeyModifiers.None or KeyModifiers.Shift) when CanNudge() => () => Document.NudgeSelected(step, 0),
            (Key.Up, KeyModifiers.None or KeyModifiers.Shift) when CanNudge() => () => Document.NudgeSelected(0, -step),
            (Key.Down, KeyModifiers.None or KeyModifiers.Shift) when CanNudge() => () => Document.NudgeSelected(0, step),
            _ => null,
        };
        action?.Invoke();
        return action is not null;

        // Elsewhere the arrows belong to lists and buttons.
        bool CanNudge() => Document.IsFocused && Document.SelectedItem is not null;
    }
}
