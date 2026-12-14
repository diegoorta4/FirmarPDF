namespace FirmaPdf.App;

/// <summary>What kind of device the app is running on. The tests change it.</summary>
internal static class Device
{
    public static bool IsAndroid { get; } = OperatingSystem.IsAndroid();

    /// <summary>Whether it is mainly used with the fingers: bigger handles and texts that say "tap".</summary>
    public static bool IsTouch { get; set; } = IsAndroid;
}
