using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using FirmaPdf.Core.Drawing;
using FirmaPdf.Core.Pdf;
using FirmaPdf.Core.Signing;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace FirmaPdf.Tests;

public class CertificateTests
{
    private const string Holder = "SOLER RUIZ, MARTA (FIRMA)";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_signature_covers_the_whole_file_and_is_valid(bool elliptic)
    {
        using var certificate = Create(Holder, elliptic: elliptic);

        var signed = PdfCertificateSigner.Sign(CreatePdf(), certificate);

        var (content, cms) = ReadSignature(signed);
        cms.CheckSignature(verifySignatureOnly: true);
        Assert.Equal(certificate.Thumbprint, cms.SignerInfos[0].Certificate!.Thumbprint);
        Assert.Equal(SHA256.HashData(content), DigestOf(cms));
        Assert.Single(PdfPageRenderer.GetPageSizes(signed));
        Assert.True(PdfStamper.HasDigitalSignature(signed));
    }

    [Fact]
    public void Changing_a_signed_file_breaks_the_signature()
    {
        using var certificate = Create(Holder);
        var signed = PdfCertificateSigner.Sign(CreatePdf(), certificate);
        signed[200] ^= 1;

        var (content, cms) = ReadSignature(signed);

        Assert.NotEqual(SHA256.HashData(content), DigestOf(cms));
    }

    [Fact]
    public void The_signature_names_its_certificate()
    {
        using var certificate = Create(Holder);

        var (_, cms) = ReadSignature(PdfCertificateSigner.Sign(CreatePdf(), certificate));

        var attribute = cms.SignerInfos[0].SignedAttributes.Cast<CryptographicAttributeObject>()
            .Single(a => a.Oid.Value == "1.2.840.113549.1.9.16.2.47");
        var reader = new AsnReader(attribute.Values[0].RawData, AsnEncodingRules.DER).ReadSequence().ReadSequence().ReadSequence();
        Assert.Equal(SHA256.HashData(certificate.RawData), reader.ReadOctetString());
    }

    [Fact]
    public void It_uses_the_european_format()
    {
        using var certificate = Create(Holder);

        var signed = PdfCertificateSigner.Sign(CreatePdf(), certificate);

        Assert.Contains("/SubFilter/ETSI.CAdES.detached", Encoding.Latin1.GetString(signed));
        // PAdES keeps the time in the PDF and not in the signature itself.
        Assert.DoesNotContain(ReadSignature(signed).Cms.SignerInfos[0].SignedAttributes.Cast<CryptographicAttributeObject>(),
            a => a.Oid.Value == "1.2.840.113549.1.9.5");
    }

    [Fact]
    public void A_form_keeps_its_fields()
    {
        using var certificate = Create(Holder);

        var signed = PdfCertificateSigner.Sign(FormPdf(), certificate);

        ReadSignature(signed).Cms.CheckSignature(verifySignatureOnly: true);
        using var document = PdfReader.Open(new MemoryStream(signed), PdfDocumentOpenMode.Import);
        var fields = document.Internals.Catalog.Elements.GetDictionary("/AcroForm")!.Elements.GetArray("/Fields")!;
        Assert.Equal(["Nombre", "Signature1"], fields.Elements.Select(f =>
            ((PdfDictionary)((PdfReference)f).Value).Elements.GetString("/T")).Order());
        Assert.Equal(2, document.Pages[0].Elements.GetArray("/Annots")!.Elements.Count);
    }

    [Fact]
    public void What_was_placed_stays_in_the_signed_file()
    {
        using var certificate = Create(Holder);
        var stamped = PdfStamper.Stamp(CreatePdf(), [new(0, new(60, 40, 50, 30), Marks.Create(MarkKind.Dot, InkColor.Blue))]);

        var signed = PdfCertificateSigner.Sign(stamped, certificate);

        Assert.Equal(PdfPageRenderer.Render(stamped, 0, 400).Pixels, PdfPageRenderer.Render(signed, 0, 400).Pixels);
    }

    [Fact]
    public void A_file_that_is_already_signed_is_rejected()
    {
        using var certificate = Create(Holder);
        var signed = PdfCertificateSigner.Sign(CreatePdf(), certificate);

        Assert.Throws<AlreadySignedException>(() => PdfCertificateSigner.Sign(signed, certificate));
    }

    [Fact]
    public void Only_certificates_that_can_sign_now_are_offered()
    {
        using var good = Create("Marta");
        using var expired = Create("Expired", from: -20, to: -10);
        using var future = Create("Future", from: 10, to: 20);
        using var encryptionOnly = Create("Encryption", X509KeyUsageFlags.KeyEncipherment);
        using var server = Create("Server", purpose: "1.3.6.1.5.5.7.3.1");
        using var withoutKey = X509CertificateLoader.LoadCertificate(good.RawData);

        var offered = SigningCertificates.Choose([good, expired, future, encryptionOnly, server, withoutKey], DateTimeOffset.Now);

        Assert.Equal([good], offered);
    }

    [Fact]
    public void The_id_card_offers_its_signing_certificate_and_not_the_one_to_log_in()
    {
        using var logIn = Create("SOLER RUIZ, MARTA (AUTENTICACIÓN)", X509KeyUsageFlags.DigitalSignature, person: "12345678Z");
        using var signing = Create(Holder, X509KeyUsageFlags.NonRepudiation, person: "12345678Z");
        using var another = Create("OTRA PERSONA", X509KeyUsageFlags.DigitalSignature, person: "87654321X");

        Assert.Equal([signing, another], SigningCertificates.Choose([logIn, signing, another], DateTimeOffset.Now));
    }

    [Fact]
    public void A_certificate_file_opens_with_its_password_only()
    {
        using var certificate = Create(Holder);
        var file = certificate.Export(X509ContentType.Pkcs12, "secreta");

        using var opened = SigningCertificates.Open(file, "secreta");

        Assert.NotNull(opened);
        ReadSignature(PdfCertificateSigner.Sign(CreatePdf(), opened)).Cms.CheckSignature(verifySignatureOnly: true);
        Assert.Null(SigningCertificates.Open(file, "otra"));
        Assert.Null(SigningCertificates.Open("not a certificate"u8.ToArray(), ""));
    }

    /// <summary>A made up certificate, signed by itself.</summary>
    internal static X509Certificate2 Create(
        string name, X509KeyUsageFlags usage = X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation,
        int from = -1, int to = 30, string? purpose = null, string? person = null, bool elliptic = false)
    {
        var subject = new X500DistinguishedNameBuilder();
        subject.AddCommonName(name);
        if (person is not null) subject.Add("2.5.4.5", person);
        using var rsa = RSA.Create(2048);
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = elliptic
            ? new CertificateRequest(subject.Build(), ec, HashAlgorithmName.SHA256)
            : new CertificateRequest(subject.Build(), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));
        if (purpose is not null) request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(purpose)], critical: false));
        return request.CreateSelfSigned(DateTimeOffset.Now.AddDays(from), DateTimeOffset.Now.AddDays(to));
    }

    internal static (byte[] Content, SignedCms Cms) ReadSignature(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var range = Regex.Match(text, @"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]");
        Assert.True(range.Success);
        var n = range.Groups.Values.Skip(1).Select(g => int.Parse(g.Value)).ToArray();
        Assert.Equal(0, n[0]);
        Assert.Equal(pdf.Length, n[2] + n[3]);
        Assert.Equal('<', text[n[1]]);
        Assert.Equal('>', text[n[2] - 1]);
        byte[] content = [.. pdf.AsSpan(0, n[1]), .. pdf.AsSpan(n[2])];
        var cms = new SignedCms(new ContentInfo(content), detached: true);
        var padded = Convert.FromHexString(text[(n[1] + 1)..(n[2] - 1)]);
        AsnDecoder.ReadEncodedValue(padded, AsnEncodingRules.BER, out _, out _, out var length);
        cms.Decode(padded[..length]);
        return (content, cms);
    }

    private static byte[] DigestOf(SignedCms cms) =>
        cms.SignerInfos[0].SignedAttributes.Cast<CryptographicAttributeObject>()
            .SelectMany(a => a.Values.Cast<AsnEncodedData>()).OfType<Pkcs9MessageDigest>().Single().MessageDigest;

    private static byte[] FormPdf()
    {
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 300] /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nombre) /V (Marta) /Rect [10 10 100 30] /P 3 0 R >>",
        ];
        var text = new StringBuilder("%PDF-1.7\n");
        List<int> offsets = [];
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(text.Length);
            text.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var start = text.Length;
        text.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) text.Append($"{offset:D10} 00000 n \n");
        text.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF");
        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static byte[] CreatePdf()
    {
        using var document = new PdfDocument();
        using (var graphics = XGraphics.FromPdfPage(document.AddPage())) graphics.DrawRectangle(XBrushes.Yellow, 0, 0, 300, 300);
        using var output = new MemoryStream();
        document.Save(output, false);
        return output.ToArray();
    }
}
