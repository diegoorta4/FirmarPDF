using Avalonia.Controls;

namespace FirmaPdf.App;

/// <summary>The developer's LinkedIn, GitHub and PayPal, opened in the browser.</summary>
public sealed partial class SupportDialog : UserControl
{
    private readonly TaskCompletionSource<bool> _result = new();

    public SupportDialog()
    {
        InitializeComponent();
        Links = [.. LinkButtons.Children.OfType<Button>()];
        foreach (var link in Links)
        {
            // The address is written as text in the XAML; it becomes a Uri here, once.
            link.Tag = new Uri((string)link.Tag!);
            link.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(this) is { } top) await top.Launcher.LaunchUriAsync((Uri)link.Tag);
            };
        }
        CloseButton.Click += (_, _) => Close();
    }

    /// <summary>The buttons of the links, each with its address in <see cref="Control.Tag"/>.</summary>
    public IReadOnlyList<Button> Links { get; }

    /// <summary>Finishes when it is closed.</summary>
    public Task<bool> Result => _result.Task;

    public void Close() => _result.TrySetResult(true);
}
