using System.Text.Json;
using FirmaPdf.Core.Drawing;

namespace FirmaPdf.Core.Storage;

/// <summary>The signature and initials kept between sessions.</summary>
public sealed record SavedSignatures(Artwork? Signature = null, Artwork? Initials = null);

/// <summary>Keeps the signatures in a file on this computer. Nothing is sent anywhere.</summary>
public sealed class SignatureStore(string folder)
{
    private string FilePath => Path.Combine(folder, "signatures.json");

    /// <summary>Folder of this user for everything the app keeps.</summary>
    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FirmaPDF");

    /// <summary>Loads the saved signatures, or none when the file is missing or damaged.</summary>
    public SavedSignatures Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<SavedSignatures>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new();
        }
    }

    /// <summary>Saves through a temporary file, so a crash never leaves half a signature.</summary>
    public void Save(SavedSignatures signatures)
    {
        Directory.CreateDirectory(folder);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(signatures));
        File.Move(temporary, FilePath, overwrite: true);
    }
}
