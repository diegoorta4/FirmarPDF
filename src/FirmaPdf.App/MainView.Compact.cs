using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace FirmaPdf.App;

// The layout for narrow screens, such as phones, and what only exists on them.
public sealed partial class MainView
{
    /// <summary>Below this width, the side panel leaves too little room for the document.</summary>
    private const double CompactWidth = 700;

    /// <summary>Below this width, the top bar uses icons and short words.</summary>
    private const double ShortBarWidth = 860;

    /// <summary>Below this height, as in a phone on its side, the tools have to fit without the introduction.</summary>
    private const double LowHeight = 480;

    private const double SidePanelWidth = 310;
    private const string OpenIcon = "M1 3H6L8 5H15V14H1Z M3 7V12H13V7Z";

    private static readonly List<Popup> OpenMenus = [];

    private IDisposable _openText = null!;
    private bool _shortBar;
    private bool _signaturesOpen;
    private bool _textOpen;
    private double _pinchZoom;
    private Popup? _touchedMenu;

    static MainView() => Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((popup, e) =>
    {
        OpenMenus.Remove(popup);
        // The tooltips are popups too, but they go away on their own.
        if (e.GetNewValue<bool>() && popup.IsLightDismissEnabled) OpenMenus.Add(popup);
    });

    /// <summary>Sends the app to the background. Set where the system has a back button.</summary>
    public static Action? Leave { get; set; }

    /// <summary>Whether the tools are at the bottom instead of at the side.</summary>
    internal bool IsCompact { get; private set; }

    private void SetUpCompact()
    {
        _openText = Localizer.Bind(OpenButton, ContentProperty, "OpenPdf");
        SignaturesButton.Click += (_, _) =>
        {
            _signaturesOpen = !_signaturesOpen;
            _textOpen = false;
            UpdateSheet();
        };
        TextPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) UpdateSheet();
        };
        Scroller.GestureRecognizers.Add(new PinchGestureRecognizer());
        Scroller.AddHandler(PinchEvent, (_, e) =>
        {
            if (_pinchZoom == 0) _pinchZoom = Document.Zoom;
            Document.SetZoom(_pinchZoom * e.Scale, e.ScaleOrigin, isFinal: false);
            e.Handled = true;
        });
        Scroller.AddHandler(PinchEndedEvent, (_, _) =>
        {
            _pinchZoom = 0;
            SetZoom(Document.Zoom);
        });
        Scroller.PropertyChanged += (_, e) =>
        {
            if (!Device.IsTouch || e.Property != ScrollViewer.ViewportProperty || _pdf is null) return;
            // The screen was turned, or the document was opened before knowing its size.
            var (before, now) = e.GetOldAndNewValue<Size>();
            if (Math.Abs(before.Width - now.Width) > 1) Dispatcher.UIThread.Post(FitWidth);
        };
        CertificatePanel.IsVisible = !Device.IsAndroid;
        // Google Play does not allow paying outside of it, so the donation link waits for its own update there.
        SupportLink.IsVisible = !Device.IsAndroid;
        SupportLink.Click += async (_, _) =>
        {
            var dialog = new SupportDialog();
            await ShowOverlayAsync(dialog, dialog.Result, dialog.Close);
        };
        if (Application.Current?.TryGetFeature<IActivatableLifetime>() is { } lifetime)
            lifetime.Activated += async (_, e) =>
            {
                // A PDF opened from another app, such as the file manager or the mail.
                if (e is FileActivatedEventArgs { Files: var files } && files.OfType<IStorageFile>().FirstOrDefault() is { } file)
                    await OpenFileAsync(file);
            };
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UseCompactLayout(e.NewSize.Width < CompactWidth);
        UseShortBar(e.NewSize.Width < ShortBarWidth);
        IntroPanel.IsVisible = e.NewSize.Height >= LowHeight;
        Sheet.MaxHeight = Math.Max(150, e.NewSize.Height * 0.5);
    }

    private void UseCompactLayout(bool compact)
    {
        if (compact == IsCompact) return;
        IsCompact = compact;
        Classes.Set("compact", compact);
        Root.ColumnDefinitions[0].Width = new GridLength(compact ? 0 : SidePanelWidth);
        SidePanel.IsVisible = ZoomBar.IsVisible = InkLabel.IsVisible = !compact;
        BottomBar.IsVisible = compact;
        TopBar.Padding = compact ? new Thickness(8, 6) : new Thickness(14, 8);
        FileName.Margin = new Thickness(compact ? 4 : 16, 0);
        HistoryBar.Margin = new Thickness(0, 0, compact ? 8 : 16, 0);
        HistoryBar.Spacing = compact ? 0 : 4;
        foreach (var button in HistoryBar.Children) button.Width = compact ? 40 : 36;
        SaveButton.Padding = new Thickness(compact ? 12 : 18, 8);
        InkPanel.Margin = new Thickness(0, compact ? 0 : 10, 0, 0);
        Status.TextWrapping = compact ? TextWrapping.Wrap : TextWrapping.NoWrap;
        Status.MaxLines = compact ? 2 : 1;

        Move(Tools, ToolsSlot, ToolsStripSlot);
        Move(EditBar, EditSlot, EditStripSlot);
        Move(InkPanel, InkSlot, InkStripSlot);
        Move(TextPanel, TextSlot, TextSheet);
        Move(SignaturesPanel, SignaturesSlot, SignaturesSheet);

        UpdateSheet();

        void Move(Control control, Panel side, Panel bottom)
        {
            var (from, to) = compact ? (side, bottom) : (bottom, side);
            from.Children.Remove(control);
            to.Children.Add(control);
        }
    }

    // The top bar needs more room than the rest, above all in some languages.
    private void UseShortBar(bool shorten)
    {
        if (shorten == _shortBar) return;
        _shortBar = shorten;
        // Without this the text would come back over the icon when the language changes.
        _openText.Dispose();
        if (shorten) OpenButton.Content = Icon(OpenIcon);
        else _openText = Localizer.Bind(OpenButton, ContentProperty, "OpenPdf");
        Localizer.Bind(OpenButton, ToolTip.TipProperty, "OpenPdf");
        Localizer.Bind(SaveButton, ContentProperty, shorten ? "Save" : "SaveCopy");
        ShowLanguages();
    }

    // The sheet leaves while something is being placed, so the document can be seen.
    private void UpdateSheet()
    {
        if (!IsCompact) return;
        if (!TextPanel.IsVisible) _textOpen = false;
        TextSheet.IsVisible = _textOpen;
        SignaturesSheet.IsVisible = _signaturesOpen;
        Sheet.IsVisible = _textOpen || _signaturesOpen;
        EditStrip.IsVisible = _pdf is not null;
    }

    private void CloseSheet()
    {
        _textOpen = _signaturesOpen = false;
        UpdateSheet();
    }

    private void OpenTextSheet()
    {
        _textOpen = true;
        _signaturesOpen = false;
        UpdateSheet();
    }

    // The back button undoes the last step, one at a time, and at the end leaves the app without closing it.
    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        // To slide from the edge, the finger has already closed the menu by touching outside it.
        if ((_touchedMenu ?? OpenMenus.LastOrDefault(IsHere)) is { } menu)
        {
            menu.Close();
            _touchedMenu = null;
        }
        else if (Overlay.IsVisible) _cancelDialog?.Invoke();
        else if (IsCompact && Sheet.IsVisible) CloseSheet();
        else if (Document.IsPlacing) Document.CancelPlacement();
        else if (Document.SelectedItem is not null) Document.ClearSelection();
        else if (Leave is { } leave) leave();
        else return;
        e.Handled = true;
    }

    private void OnTouchStarted(object? sender, PointerPressedEventArgs e) => _touchedMenu = OpenMenus.LastOrDefault(IsHere);

    private void OnTouchEnded(object? sender, PointerReleasedEventArgs e) => _touchedMenu = null;

    private bool IsHere(Popup popup) => TopLevel.GetTopLevel(popup.PlacementTarget ?? popup) == _topLevel;

    // Keeps the text box above the on-screen keyboard.
    private void OnKeyboardChanged(object? sender, InputPaneStateEventArgs e)
    {
        var keyboard = e.NewState == InputPaneState.Open ? e.EndRect.Height : 0;
        var bar = _topLevel?.InsetsManager?.SafeAreaPadding.Bottom ?? 0;
        ((Control)Root.Parent!).Margin = new Thickness(0, 0, 0, Math.Max(0, keyboard - bar));
    }
}
