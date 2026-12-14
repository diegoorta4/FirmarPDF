using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Avalonia.Android;
using FirmaPdf.App;

namespace FirmaPdf.Android;

[Activity(
    Label = "FirmarPDF",
    Theme = "@style/FirmarPdfTheme",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTask,
    // Without these Android closes the screen, and the work on it, when the phone is turned.
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize
        | ConfigChanges.ScreenLayout | ConfigChanges.Density | ConfigChanges.UiMode | ConfigChanges.Keyboard
        | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation | ConfigChanges.Locale | ConfigChanges.LayoutDirection
        | ConfigChanges.FontScale)]
// Offers the app to open the PDFs of other apps, such as the file manager and the mail.
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataMimeType = "application/pdf", DataSchemes = ["content", "file"])]
public sealed class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        MainView.Leave = () => MoveTaskToBack(true);
    }
}
