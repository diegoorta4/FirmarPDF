using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Platform;

namespace FirmaPdf.App;

/// <summary>The version, the privacy policy and the licences of the app and of what it includes.</summary>
public sealed partial class AboutDialog : UserControl
{
    private readonly TaskCompletionSource<bool> _result = new();

    public AboutDialog()
    {
        InitializeComponent();
        Localizer.Bind(VersionText, TextBlock.TextProperty, "Version", typeof(AboutDialog).Assembly.GetName().Version!.ToString(3));
        LicenseLines.ItemTemplate = new FuncDataTemplate<string>((line, _) =>
            new TextBlock { Text = line, FontSize = 11, TextWrapping = TextWrapping.Wrap });
        LicensesButton.Click += (_, _) => ShowLicenses(!LicenseLines.IsVisible);
        CloseButton.Click += (_, _) => Close();
    }

    /// <summary>Finishes when it is closed.</summary>
    public Task<bool> Result => _result.Task;

    public void Close() => _result.TrySetResult(true);

    private void ShowLicenses(bool show)
    {
        LicenseLines.ItemsSource ??= ReadLines("LICENSE").Append("").Concat(ReadLines("THIRD-PARTY-NOTICES.txt")).ToList();
        LicenseLines.IsVisible = show;
        PrivacyPage.IsVisible = !show;
        Localizer.Bind(LicensesButton, ContentProperty, show ? "PrivacyTitle" : "Licenses");
    }

    private static IEnumerable<string> ReadLines(string name)
    {
        using var reader = new StreamReader(AssetLoader.Open(new Uri($"avares://FirmaPdf.App/Assets/{name}")));
        while (reader.ReadLine() is { } line) yield return line;
    }
}
