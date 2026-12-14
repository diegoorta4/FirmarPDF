using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FirmaPdf.Core.Signing;

/// <summary>Finds the certificates that a person can sign with.</summary>
public static class SigningCertificates
{
    private const string PersonNumber = "2.5.4.5";

    // Uses that go with a personal certificate. One only for web servers or programs is not offered.
    private static readonly HashSet<string> PersonalUses =
    [
        "2.5.29.37.0", // Any
        "1.3.6.1.5.5.7.3.2", // Identification
        "1.3.6.1.5.5.7.3.4", // Email
        "1.3.6.1.5.5.7.3.36", // Documents
        "1.3.6.1.4.1.311.10.3.12", // Documents, Microsoft
        "1.2.840.113583.1.1.5", // Documents, Adobe
    ];

    /// <summary>
    /// The ones installed in Windows for this user. Those of an electronic ID card are among them
    /// while the card is in the reader. The caller disposes them.
    /// </summary>
    public static IReadOnlyList<X509Certificate2> Find()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var all = store.Certificates.ToArray();
        var chosen = Choose(all, DateTimeOffset.Now);
        foreach (var certificate in all.Except(chosen)) certificate.Dispose();
        return chosen;
    }

    /// <summary>Opens a .p12 or .pfx file, or returns null if it or its password is wrong.</summary>
    public static X509Certificate2? Open(byte[] file, string password)
    {
        try
        {
            // The key stays in memory: nothing is installed or written to the disk.
            return X509CertificateLoader.LoadPkcs12(file, password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Whether it has its key, is in date and is meant for a person to sign.</summary>
    public static bool CanSign(X509Certificate2 certificate, DateTimeOffset now)
    {
        if (!certificate.HasPrivateKey || now < certificate.NotBefore || now > certificate.NotAfter) return false;
        var uses = certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().FirstOrDefault();
        return (Usage(certificate) & (X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation)) != 0
            && (uses is null || uses.EnhancedKeyUsages.Cast<Oid>().Any(o => PersonalUses.Contains(o.Value!)));
    }

    /// <summary>
    /// Leaves the ones that can sign. Electronic ID cards carry one certificate to sign and another
    /// to log in: the second is left out, because a document signed with it may not be accepted.
    /// </summary>
    internal static IReadOnlyList<X509Certificate2> Choose(IReadOnlyCollection<X509Certificate2> certificates, DateTimeOffset now)
    {
        var usable = certificates.Where(c => CanSign(c, now)).ToList();
        var signers = usable.Where(IsForSigning).Select(Person).Where(p => p.Number is not null).ToHashSet();
        return [.. usable.Where(c => IsForSigning(c) || !signers.Contains(Person(c)))];
    }

    private static bool IsForSigning(X509Certificate2 certificate) => Usage(certificate).HasFlag(X509KeyUsageFlags.NonRepudiation);

    private static X509KeyUsageFlags Usage(X509Certificate2 certificate) =>
        certificate.Extensions.OfType<X509KeyUsageExtension>().FirstOrDefault()?.KeyUsages ?? X509KeyUsageFlags.NonRepudiation;

    private static (string? Number, string Country) Person(X509Certificate2 certificate) =>
        (Part(certificate, PersonNumber), Part(certificate, "2.5.4.6") ?? "");

    private static string? Part(X509Certificate2 certificate, string oid) =>
        certificate.SubjectName.EnumerateRelativeDistinguishedNames()
            .Where(n => !n.HasMultipleElements && n.GetSingleElementType().Value == oid)
            .Select(n => n.GetSingleElementValue()).FirstOrDefault();
}
