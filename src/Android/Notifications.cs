using Android.App;
using Android.Content;
using Android.Content.PM;
using AndroidX.Core.App;
using TradingHelper.Core;

namespace TradingHelper.Mobile;

internal static class Notifications
{
    public const string FromAlert = "des-d-un-avis";
    private const string Channel = "nivells";
    private const string Permission = "android.permission.POST_NOTIFICATIONS";

    /// <summary>Demana permís per avisar, una sola vegada: si la persona diu que no, no s'hi insisteix.</summary>
    public static void AskOnce(Activity activity)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33) || activity.CheckSelfPermission(Permission) == Android.Content.PM.Permission.Granted) return;
        var settings = activity.GetSharedPreferences("avisos", FileCreationMode.Private)!;
        if (settings.GetBoolean("demanat", false)) return;
        settings.Edit()!.PutBoolean("demanat", true)!.Apply();
        activity.RequestPermissions([Permission], 1);
    }

    public static bool Allowed(Context context) => NotificationManagerCompat.From(context)!.AreNotificationsEnabled();

    public static void Show(Context context, LevelAlert alert)
    {
        var manager = NotificationManagerCompat.From(context)!;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            // Sense so: la comprovació es fa després del tancament, que aquí sovint és de nit.
            var channel = new NotificationChannel(Channel, "Idees per vigilar", NotificationImportance.Default) { Description = "Quan una acció tanca a l'altra banda del nivell que vigiles." };
            channel.SetSound(null, null);
            channel.EnableVibration(false);
            manager.CreateNotificationChannel(channel);
        }
        var open = new Intent(context, typeof(MainActivity)).PutExtra(FromAlert, true).AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var notification = new NotificationCompat.Builder(context, Channel)
            .SetSmallIcon(Resource.Drawable.avis)!
            .SetContentTitle(alert.Title)!
            .SetContentText(alert.Text)!
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(alert.Text))!
            .SetContentIntent(PendingIntent.GetActivity(context, 0, open, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable))!
            .SetSilent(true)!
            .SetAutoCancel(true)!
            .Build()!;
        // Un avís per idea: si torna a passar el nivell, el nou substitueix l'antic.
        manager.Notify(alert.Idea.Id.ToString(), 0, notification);
    }
}
