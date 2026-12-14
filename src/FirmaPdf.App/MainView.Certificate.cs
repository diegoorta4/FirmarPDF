using System.Security.Cryptography.X509Certificates;
using FirmaPdf.Core.Pdf;
using FirmaPdf.Core.Signing;

namespace FirmaPdf.App;

// Signing with a certificate.
public sealed partial class MainView
{
    /// <summary>Where the certificates come from. The tests use made up ones.</summary>
    internal Func<IReadOnlyList<X509Certificate2>> FindCertificates { get; init; } = SigningCertificates.Find;

    private async Task SignWithCertificateAsync()
    {
        if (_pdf is null)
        {
            ShowStatus("OpenFirst");
            return;
        }
        if (PdfStamper.HasDigitalSignature(_pdf))
        {
            ShowStatus("CannotSignAgain");
            return;
        }
        var dialog = new CertificateDialog(FindCertificates);
        using var certificate = await ShowOverlayAsync(dialog, dialog.Result, dialog.Cancel);
        if (certificate is not null) await SaveAsync(certificate);
    }
}
