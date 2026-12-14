using System.Security.Cryptography;
using System.Text.Json;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.Core.Storage;

/// <summary>The signature and initials kept between sessions.</summary>
public sealed record SavedSignatures(Artwork? Signature = null, Artwork? Initials = null);

/// <summary>
/// Keeps the signatures in a file on this device, encrypted by the system for the current user:
/// another user, or another device, can't open a copy of it. Nothing is sent anywhere.
/// </summary>
/// <param name="folder">Where the file is.</param>
/// <param name="protector">What encrypts it. Windows, if it is not given.</param>
public sealed class SignatureStore(string folder, ISecretProtector? protector = null)
{
    private readonly ISecretProtector _protector = protector ?? new WindowsProtector();

    private string FilePath => Path.Combine(folder, "signatures.dat");

    // Version 1.0 kept them here without encryption.
    private string PlainPath => Path.Combine(folder, "signatures.json");

    /// <summary>
    /// Loads the saved signatures, or none when the file is missing, damaged or from another user.
    /// Signatures saved without encryption are encrypted on the way.
    /// </summary>
    public SavedSignatures Load() => TakePlainFile() ?? Read(FilePath, _protector.Unprotect) ?? new();

    /// <summary>Saves through a temporary file, so a crash never leaves half a signature.</summary>
    /// <exception cref="CryptographicException">The system could not encrypt the file. Nothing is saved.</exception>
    public void Save(SavedSignatures signatures)
    {
        var encrypted = _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(signatures));
        Directory.CreateDirectory(folder);
        var temporary = FilePath + ".tmp";
        File.WriteAllBytes(temporary, encrypted);
        File.Move(temporary, FilePath, overwrite: true);
        File.Delete(PlainPath);
    }

    private SavedSignatures? TakePlainFile()
    {
        if (!File.Exists(PlainPath)) return null;
        // Only newer than the encrypted file if version 1.0 has been used again since.
        var isLatest = !File.Exists(FilePath) || File.GetLastWriteTimeUtc(PlainPath) > File.GetLastWriteTimeUtc(FilePath);
        var signatures = isLatest ? Read(PlainPath, plain => plain) : null;
        try
        {
            if (signatures is not null) Save(signatures);
            else if (!isLatest) File.Delete(PlainPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or PlatformNotSupportedException)
        {
            // It stays as it was and is tried again the next time.
        }
        return signatures;
    }

    private static SavedSignatures? Read(string path, Func<byte[], byte[]> decode)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<SavedSignatures>(decode(File.ReadAllBytes(path))) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or CryptographicException)
        {
            return null;
        }
    }
}
