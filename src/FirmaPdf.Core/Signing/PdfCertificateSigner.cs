using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using FirmaPdf.Core.Pdf;
using PdfSharp.Drawing;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Signatures;

namespace FirmaPdf.Core.Signing;

/// <summary>The PDF already has a certificate signature, which signing again would break.</summary>
public sealed class AlreadySignedException : Exception;

/// <summary>Adds a certificate signature to a PDF.</summary>
public static class PdfCertificateSigner
{
    /// <summary>
    /// Returns a signed copy of <paramref name="pdf"/>. The signature is not drawn on the page.
    /// Windows asks for the PIN or the permission of the certificate if it has one.
    /// </summary>
    /// <param name="window">Window that the PIN dialog belongs to, if any.</param>
    /// <exception cref="AlreadySignedException">The file has a certificate signature.</exception>
    /// <exception cref="OperationCanceledException">The user closed the PIN dialog.</exception>
    /// <exception cref="CryptographicException">The certificate could not sign.</exception>
    /// <exception cref="PdfReaderException">The file is damaged or protected against changes.</exception>
    public static byte[] Sign(byte[] pdf, X509Certificate2 certificate, IntPtr window = 0)
    {
        if (PdfStamper.HasDigitalSignature(pdf)) throw new AlreadySignedException();
        using var input = new MemoryStream(pdf, writable: false);
        using var document = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
        using var output = new MemoryStream();
        DigitalSignatureHandler.ForDocument(document, new Signer(certificate, window, output), new DigitalSignatureOptions
        {
            AppName = "FirmarPDF",
            AppearanceHandler = new Invisible(),
            Rectangle = new XRect(0, 0, 0, 0),
        });
        document.Save(output, closeStream: false);
        return output.ToArray();
    }

    private sealed class Invisible : IAnnotationAppearanceHandler
    {
        public void DrawAppearance(XGraphics gfx, XRect rect) { }
    }

    // The one included in PDFsharp signs twice, the first time only to know the size, so it would ask for the PIN twice.
    private sealed class Signer(X509Certificate2 certificate, IntPtr window, MemoryStream output) : IDigitalSigner
    {
        // For the digests, the attributes and a signature of up to 8192 bits.
        private const int SizeWithoutCertificates = 4096;

        private const string SigningCertificateV2 = "1.2.840.113549.1.9.16.2.47";

        private readonly X509Certificate2Collection _issuers = Issuers(certificate);

        public string CertificateName => certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);

        public Task<int> GetSignatureSizeAsync() =>
            Task.FromResult(SizeWithoutCertificates + certificate.RawData.Length + _issuers.Sum(c => c.RawData.Length));

        public Task<byte[]> GetSignatureAsync(Stream stream)
        {
            UseEuropeanFormat();
            // This stream can be read but not copied.
            var content = new byte[stream.Length];
            stream.ReadExactly(content);
            using var key = Key();
            var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificate, key)
            {
                DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), // SHA-256
                IncludeOption = X509IncludeOption.EndCertOnly,
            };
            signer.Certificates.AddRange(_issuers);
            signer.SignedAttributes.Add(CertificateReference());
            var cms = new SignedCms(new ContentInfo(content), detached: true);
            try
            {
                cms.ComputeSignature(signer, silent: false);
            }
            catch (CryptographicException e) when (IsCancellation(e))
            {
                throw new OperationCanceledException(null, e);
            }
            return Task.FromResult(cms.Encode());
        }

        // PDFsharp always writes the name of Adobe's older format. Both have the same length, so it can be
        // changed in the file that is about to be signed.
        private void UseEuropeanFormat()
        {
            var file = output.GetBuffer().AsSpan(0, (int)output.Length);
            var position = file.LastIndexOf("/SubFilter/adbe.pkcs7.detached"u8);
            if (position < 0) throw new InvalidOperationException("The signature was not found in the file.");
            "/SubFilter/ETSI.CAdES.detached"u8.CopyTo(file[position..]);
        }

        private AsymmetricAlgorithm Key()
        {
            AsymmetricAlgorithm? key = certificate.GetRSAPrivateKey() ?? (AsymmetricAlgorithm?)certificate.GetECDsaPrivateKey();
            if (OperatingSystem.IsWindows() && window != 0)
            {
                // Otherwise the PIN dialog may open behind the app.
                if (key is RSACng rsa) rsa.Key.ParentWindowHandle = window;
                else if (key is ECDsaCng ecdsa) ecdsa.Key.ParentWindowHandle = window;
            }
            return key ?? throw new CryptographicException("The certificate has no RSA or ECDSA key.");
        }

        // Ties the signature to this certificate, as the European format (PAdES) asks for.
        private AsnEncodedData CertificateReference()
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
            using (writer.PushSequence())
            using (writer.PushSequence())
                writer.WriteOctetString(SHA256.HashData(certificate.RawData));
            return new AsnEncodedData(new Oid(SigningCertificateV2), writer.Encode());
        }

        // Only what this computer already has: the app never connects to the Internet.
        private static X509Certificate2Collection Issuers(X509Certificate2 certificate)
        {
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.DisableCertificateDownloads = true;
            chain.Build(certificate);
            return [.. chain.ChainElements.Skip(1).Select(e => e.Certificate).Where(c => c.Subject != c.Issuer)];
        }

        private static bool IsCancellation(CryptographicException e) => (uint)e.HResult is
            0x800704C7 // ERROR_CANCELLED
            or 0x8010006E // SCARD_W_CANCELLED_BY_USER
            or 0x80100002 // SCARD_E_CANCELLED
            or 0x80090036; // NTE_USER_CANCELLED
    }
}
