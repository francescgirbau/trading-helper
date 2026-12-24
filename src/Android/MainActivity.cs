using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;

namespace TradingHelper.Mobile;

[Activity(Label = "Trading Helper", Theme = "@style/AppTheme", Icon = "@mipmap/icon", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    WindowSoftInputMode = Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity
{
    /// <summary>La pantalla és a la vista: els avisos ja hi surten i no cal cap notificació.</summary>
    internal static bool IsVisible { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // En girar la pantalla Android torna a passar el mateix Intent, i no s'ha de tornar a la llista.
        if (savedInstanceState is null) OpenFromAlert(Intent);
        TradingHelper.App.App.Watching = () => Notifications.AskOnce(this);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        OpenFromAlert(intent);
    }

    protected override void OnStart() { base.OnStart(); IsVisible = true; }
    protected override void OnStop() { IsVisible = false; base.OnStop(); }

    private static void OpenFromAlert(Intent? intent)
    {
        if (intent?.GetBooleanExtra(Notifications.FromAlert, false) == true) TradingHelper.App.App.ShowIdeas();
    }
}

[Application]
public class MainApplication(nint handle, JniHandleOwnership transfer) : AvaloniaAndroidApplication<TradingHelper.App.App>(handle, transfer)
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).WithInterFont();

    public override void OnCreate()
    {
        TradingHelper.App.App.Updater = new AndroidUpdater(this);
        base.OnCreate();
        LevelJob.Schedule(this);
    }
}
