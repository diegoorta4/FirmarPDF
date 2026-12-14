using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace FirmaPdf.App;

public sealed partial class App : Application
{
    /// <summary>Creates the interface where there are no windows, as on Android.</summary>
    public static Func<MainView> CreateMainView { get; set; } = () => new MainView();

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow(desktop.Args?.FirstOrDefault());
        else if (ApplicationLifetime is IActivityApplicationLifetime activity)
            activity.MainViewFactory = CreateMainView;
        base.OnFrameworkInitializationCompleted();
    }
}
