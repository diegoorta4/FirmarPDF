using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Core.Content;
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
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataMimeType = Pdf, DataSchemes = ["content", "file"])]
public sealed class MainActivity : AvaloniaMainActivity
{
    private const string Pdf = "application/pdf";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        MainView.Leave = () => MoveTaskToBack(true);
        MainView.Share = SharePdf;
    }

    // The app that is chosen may read this file, and nothing else.
    private void SharePdf(Uri path)
    {
        var file = global::Android.Net.Uri.Parse(path.OriginalString);
        var intent = new Intent(Intent.ActionSend);
        intent.SetType("application/pdf");
        intent.PutExtra(Intent.ExtraStream, file);
        intent.ClipData = ClipData.NewRawUri((string?)null, file);
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        StartActivity(Intent.CreateChooser(intent, (string?)null));
    }

    // Avalonia takes the key as one step back and then Android asks for another. Only Android's is kept.
    public override bool DispatchKeyEvent(KeyEvent? e) =>
        e?.KeyCode == Keycode.Back
            ? e.Dispatch(this, Window?.DecorView.KeyDispatcherState, this)
            : base.DispatchKeyEvent(e);

    public override void StartActivityForResult(Intent? intent, int requestCode, Bundle? options) =>
        base.StartActivityForResult(AsPdf(intent), requestCode, options);

    /// <summary>
    /// Avalonia asks for a new file without saying its kind. Then Android calls the second one "name.pdf (1)", which no
    /// app opens, instead of "name (1).pdf".
    /// </summary>
    private static Intent? AsPdf(Intent? intent)
    {
        // It comes inside the request to choose an app.
        if (intent?.Action == Intent.ActionChooser
            && IntentCompat.GetParcelableExtra(intent, Intent.ExtraIntent, Java.Lang.Class.FromType(typeof(Intent)))
                is Intent { Action: Intent.ActionCreateDocument } request)
        {
            request.SetType(Pdf);
            intent.PutExtra(Intent.ExtraIntent, request);
        }
        return intent;
    }
}
