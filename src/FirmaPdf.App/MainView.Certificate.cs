using System.Security.Cryptography.X509Certificates;
using FirmaPdf.Core.Pdf;
using FirmaPdf.Core.Signing;

namespace FirmaPdf.App;

// Signing with a certificate.
public sealed partial class MainView
{
    private CertificateDialog? _certificateDialog;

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
        _certificateDialog = new CertificateDialog(FindCertificates);
        using var certificate = await ShowOverlayAsync(_certificateDialog, _certificateDialog.Result);
        _certificateDialog = null;
        if (certificate is not null) await SaveAsync(certificate);
    }
}
