using Android.App;
using Android.Content.PM;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;

namespace TradingHelper.Mobile;

[Activity(Label = "Trading Helper", Theme = "@style/AppTheme", Icon = "@mipmap/icon", MainLauncher = true,
    WindowSoftInputMode = Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity;

[Application]
public class MainApplication(nint handle, JniHandleOwnership transfer) : AvaloniaAndroidApplication<TradingHelper.App.App>(handle, transfer)
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).WithInterFont();

    public override void OnCreate()
    {
        TradingHelper.App.App.Updater = new AndroidUpdater(this);
        base.OnCreate();
    }
}
