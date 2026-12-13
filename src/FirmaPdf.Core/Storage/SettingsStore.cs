using System.Text.Json;

namespace FirmaPdf.Core.Storage;

/// <summary>What the person chose in the app.</summary>
/// <param name="Language">Language code, or null to follow the system.</param>
public sealed record AppSettings(string? Language = null);

/// <summary>Keeps the settings in a file next to the signatures.</summary>
public sealed class SettingsStore(string folder)
{
    private string FilePath => Path.Combine(folder, "settings.json");

    /// <summary>Loads the settings, or the default ones when the file is missing or damaged.</summary>
    public AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings));
    }
}
