using Avalonia.Controls;
using Avalonia.Platform;

namespace FirmaPdf.App;

/// <summary>Desktop window. Everything else lives in <see cref="MainView"/>, so Android can reuse it.</summary>
public sealed class MainWindow : Window
{
    private readonly MainView _view = new();
    private bool _closeConfirmed;

    public MainWindow() : this(null) { }

    public MainWindow(string? fileToOpen)
    {
        Title = "FirmarPDF";
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://FirmaPdf.App/Assets/icon.ico")));
        Width = 1200;
        Height = 820;
        MinWidth = 760;
        MinHeight = 520;
        Content = _view;
        if (fileToOpen is not null) Opened += async (_, _) => await _view.OpenPathAsync(fileToOpen);
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_closeConfirmed || !_view.HasUnsavedChanges) return;
        e.Cancel = true;
        if (!await _view.ConfirmDiscardAsync()) return;
        _closeConfirmed = true;
        Close();
    }
}
