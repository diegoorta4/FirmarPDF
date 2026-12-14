using Android.App;
using Android.Runtime;
using Avalonia.Android;
using FirmaPdf.App;

namespace FirmaPdf.Android;

[Application]
public sealed class MainApplication(nint reference, JniHandleOwnership transfer)
    : AvaloniaAndroidApplication<App.App>(reference, transfer)
{
    public override void OnCreate()
    {
        App.App.CreateMainView = () => new MainView(FilesDir!.AbsolutePath, new KeystoreProtector());
        base.OnCreate();
    }
}
