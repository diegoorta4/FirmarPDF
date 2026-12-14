using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using FirmaPdf.Core.Signing;

namespace FirmaPdf.App;

/// <summary>Asks which certificate to sign with: one installed in Windows, an ID card or a file.</summary>
public sealed partial class CertificateDialog : UserControl
{
    private readonly TaskCompletionSource<X509Certificate2?> _result = new();
    private readonly Func<IReadOnlyList<X509Certificate2>> _find;
    private readonly List<X509Certificate2> _fromFiles = [];
    private IReadOnlyList<X509Certificate2> _installed = [];
    private byte[]? _file;
    private bool _closed;

    public CertificateDialog() : this(SigningCertificates.Find) { }

    /// <param name="find">Gives the certificates of this computer. The dialog disposes them.</param>
    public CertificateDialog(Func<IReadOnlyList<X509Certificate2>> find)
    {
        _find = find;
        InitializeComponent();
        Certificates.SelectionChanged += (_, _) => SignButton.IsEnabled = Selected is not null;
        SearchButton.Click += async (_, _) => await SearchAsync();
        FileButton.Click += async (_, _) => await ChooseFileAsync();
        OpenButton.Click += (_, _) => OpenFile();
        PasswordBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            OpenFile();
        };
        CancelButton.Click += (_, _) => Cancel();
        SignButton.Click += (_, _) => _result.TrySetResult(Selected);
    }

    /// <summary>Finishes with the chosen certificate, which the caller disposes, or null if it was cancelled.</summary>
    public Task<X509Certificate2?> Result => _result.Task;

    private X509Certificate2? Selected => (Certificates.SelectedItem as Control)?.Tag as X509Certificate2;

    public void Cancel() => _result.TrySetResult(null);

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        await SearchAsync();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _closed = true;
        Cancel();
        PasswordBox.Text = "";
        Release([.. _installed, .. _fromFiles]);
    }

    private void Release(IEnumerable<X509Certificate2> certificates)
    {
        var chosen = _result.Task.IsCompleted ? _result.Task.Result : null;
        foreach (var certificate in certificates)
            if (!ReferenceEquals(certificate, chosen)) certificate.Dispose();
    }

    private async Task SearchAsync()
    {
        SearchButton.IsEnabled = false;
        IReadOnlyList<X509Certificate2> found = [];
        try
        {
            found = await Task.Run(_find);
            ShowError(null);
        }
        catch (CryptographicException e)
        {
            ShowError("CertificatesNotRead", e.Message);
        }
        if (_closed)
        {
            Release(found);
            return;
        }
        var selected = Selected?.Thumbprint;
        var previous = _installed;
        _installed = found;
        ShowCertificates(selected);
        Release(previous);
        SearchButton.IsEnabled = true;
    }

    private void ShowCertificates(string? selected)
    {
        var rows = _fromFiles.Concat(_installed).Select(Row).ToList();
        Certificates.ItemsSource = rows;
        Certificates.SelectedItem = rows.FirstOrDefault(r => ((X509Certificate2)r.Tag!).Thumbprint == selected)
            ?? (rows.Count == 1 ? rows[0] : null);
        EmptyText.IsVisible = rows.Count == 0;
    }

    private static Control Row(X509Certificate2 certificate)
    {
        var holder = certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        var info = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        Localizer.Bind(info, TextBlock.TextProperty, "CertificateInfo",
            certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: true),
            certificate.NotAfter.ToString("d", CultureInfo.CurrentCulture));
        var row = new StackPanel
        {
            Tag = certificate,
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = holder, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                info,
            },
        };
        AutomationProperties.SetName(row, holder);
        return row;
    }

    private async Task ChooseFileAsync()
    {
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localizer.T("ChooseCertificateFile"),
            FileTypeFilter = [new FilePickerFileType(Localizer.T("CertificateFiles")) { Patterns = ["*.p12", "*.pfx"] }],
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            AskPassword(files[0].Name, buffer.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError("CertificatesNotRead", e.Message);
        }
    }

    /// <summary>Asks for the password of a certificate file.</summary>
    internal void AskPassword(string name, byte[] file)
    {
        _file = file;
        ShowError(null);
        Localizer.Bind(PasswordLabel, TextBlock.TextProperty, "CertificatePassword", name);
        PasswordBox.Text = "";
        PasswordPanel.IsVisible = true;
        PasswordBox.Focus();
    }

    private void OpenFile()
    {
        if (_file is null) return;
        var certificate = SigningCertificates.Open(_file, PasswordBox.Text ?? "");
        if (certificate is null)
        {
            ShowError("WrongCertificateFile");
            return;
        }
        if (!SigningCertificates.CanSign(certificate, DateTimeOffset.Now))
        {
            certificate.Dispose();
            ShowError("CertificateCannotSign");
            return;
        }
        ShowError(null);
        _file = null;
        PasswordBox.Text = "";
        PasswordPanel.IsVisible = false;
        _fromFiles.Add(certificate);
        ShowCertificates(certificate.Thumbprint);
    }

    private void ShowError(string? key, params object[] args)
    {
        ErrorText.IsVisible = key is not null;
        if (key is not null) Localizer.Bind(ErrorText, TextBlock.TextProperty, key, args);
    }
}
