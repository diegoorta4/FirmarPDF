namespace FirmaPdf.Core.Storage;

/// <summary>Finds the folder where the app keeps the signatures and the settings.</summary>
public static class AppFolder
{
    private const string Name = "FirmarPDF";

    // The app was called like this up to version 1.1.
    private const string FormerName = "FirmaPDF";

    /// <summary>Folder of this user. What was saved under the former name is moved to it.</summary>
    public static string Default => In(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>The folder inside <paramref name="parent"/>, or the former one while it can't be moved.</summary>
    public static string In(string parent)
    {
        var current = Path.Combine(parent, Name);
        var former = Path.Combine(parent, FormerName);
        if (Directory.Exists(current) || !Directory.Exists(former)) return current;
        try
        {
            Directory.Move(former, current);
            return current;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is tried again the next time.
            return former;
        }
    }
}
