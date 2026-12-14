using System.Security.Cryptography.X509Certificates;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using FirmaPdf.App;
using FirmaPdf.Core.Signing;
using FirmaPdf.Core.Storage;
using PdfSharp.Pdf;
using static FirmaPdf.Tests.InterfaceTests;

namespace FirmaPdf.Tests;

public sealed class CertificateInterfaceTests : IDisposable
{
    private const string Holder = "SOLER RUIZ, MARTA (FIRMA)";

    private readonly string _folder = Directory.CreateTempSubdirectory("FirmaPdfTests").FullName;
    private IReadOnlyList<X509Certificate2> _installed = [];

    [AvaloniaFact]
    public async Task Signs_with_the_chosen_certificate()
    {
        _installed = [CertificateTests.Create("OTRA PERSONA"), CertificateTests.Create(Holder)];
        var thumbprint = _installed[1].Thumbprint;
        var (window, view, dialog) = await OpenDialogAsync();
        Assert.Equal(2, dialog.Certificates.ItemCount);
        Assert.False(dialog.SignButton.IsEnabled);

        dialog.Certificates.SelectedIndex = 1;
        await PumpAsync(50);
        Capture(window, "15-certificado");
        Assert.True(dialog.SignButton.IsEnabled);
        Assert.Equal(thumbprint, ((X509Certificate2)((Control)dialog.Certificates.SelectedItem!).Tag!).Thumbprint);

        byte[]? signed = null;
        using var certificate = CertificateTests.Create(Holder);
        await view.WriteCopyAsync("copia.pdf", bytes =>
        {
            Assert.False(view.IsEnabled);
            signed = bytes;
            return Task.CompletedTask;
        }, certificate);

        var (_, cms) = CertificateTests.ReadSignature(signed!);
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Equal(certificate.Thumbprint, cms.SignerInfos[0].Certificate!.Thumbprint);
        Assert.Equal(Localizer.T("SignedCopySaved", "copia.pdf"), view.Status.Text);
        Assert.True(view.IsEnabled);
    }

    [AvaloniaFact]
    public async Task Finds_the_id_card_when_it_is_put_in_the_reader()
    {
        var (window, view, dialog) = await OpenDialogAsync();
        Assert.True(dialog.EmptyText.IsVisible);
        Capture(window, "16-sin-certificados");

        _installed = [CertificateTests.Create(Holder)];
        Click(window, Center(dialog.SearchButton, window));
        await PumpAsync(300);

        Assert.False(dialog.EmptyText.IsVisible);
        Assert.True(dialog.SignButton.IsEnabled);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await PumpAsync(50);
        Assert.Null(await dialog.Result);
        Assert.False(view.Overlay.IsVisible);
    }

    [AvaloniaFact]
    public async Task A_certificate_file_needs_the_right_password()
    {
        using var certificate = CertificateTests.Create(Holder);
        var (window, _, dialog) = await OpenDialogAsync();

        dialog.AskPassword("marta.p12", certificate.Export(X509ContentType.Pkcs12, "secreta"));
        dialog.PasswordBox.Text = "otra";
        await PumpAsync(50);
        Click(window, Center(dialog.OpenButton, window));
        await PumpAsync(50);
        Assert.True(dialog.ErrorText.IsVisible);
        Assert.False(dialog.SignButton.IsEnabled);
        Capture(window, "17-clave-certificado");

        dialog.PasswordBox.Text = "secreta";
        Click(window, Center(dialog.OpenButton, window));
        await PumpAsync(50);

        Assert.False(dialog.ErrorText.IsVisible);
        Assert.False(dialog.PasswordPanel.IsVisible);
        Assert.True(dialog.SignButton.IsEnabled);
        Assert.Equal("", dialog.PasswordBox.Text);
    }

    [AvaloniaFact]
    public async Task An_already_signed_document_is_not_signed_again()
    {
        using var certificate = CertificateTests.Create(Holder);
        var (window, view) = await OpenAsync(PdfCertificateSigner.Sign(OnePage(), certificate));

        Click(window, Center(view.CertificateButton, window));
        await PumpAsync(100);

        Assert.False(view.Overlay.IsVisible);
        Assert.Equal(Localizer.T("CannotSignAgain"), view.Status.Text);
    }

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
        foreach (var certificate in _installed) certificate.Dispose();
        Assert.Empty(Localizer.Missing);
    }

    private async Task<(Window, MainView, CertificateDialog)> OpenDialogAsync()
    {
        var (window, view) = await OpenAsync(OnePage());
        Click(window, Center(view.CertificateButton, window));
        await PumpAsync(300);
        return (window, view, window.GetVisualDescendants().OfType<CertificateDialog>().Single());
    }

    private async Task<(Window, MainView)> OpenAsync(byte[] pdf)
    {
        new SettingsStore(_folder).Save(new("es"));
        var path = Path.Combine(_folder, "contrato.pdf");
        File.WriteAllBytes(path, pdf);
        var view = new MainView(_folder) { FindCertificates = () => _installed };
        var window = new Window { Width = 1200, Height = 820, Content = view };
        window.Show();
        await view.OpenPathAsync(path);
        await PumpAsync(300);
        return (window, view);
    }

    private static byte[] OnePage()
    {
        using var document = new PdfDocument();
        document.AddPage();
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }

    private static void Capture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("FIRMAPDF_SCREENSHOTS") is { } folder)
            window.CaptureRenderedFrame()?.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
    }
}
