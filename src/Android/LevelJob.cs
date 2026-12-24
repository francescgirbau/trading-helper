using Android.App;
using Android.App.Job;
using Android.Content;
using TradingHelper.App;
using TradingHelper.Core;

namespace TradingHelper.Mobile;

/// <summary>
/// Android l'obre cada hora aproximadament, encara que el programa estigui tancat, per mirar si alguna idea per vigilar ha tancat a
/// l'altra banda del nivell. L'hora exacta la tria Android per estalviar bateria: amb el telèfon quiet pot trigar força més.
/// </summary>
[Service(Name = "com.francescgirbau.tradinghelper.LevelJob", Permission = "android.permission.BIND_JOB_SERVICE", Exported = true)]
public class LevelJob : JobService
{
    private const int Id = 1;
    private CancellationTokenSource? _stop;

    public static void Schedule(Context context)
    {
        var scheduler = (JobScheduler)context.GetSystemService(JobSchedulerService)!;
        // Tornar-lo a programar reiniciaria el compte de l'hora cada vegada que s'obre el programa.
        if (scheduler.AllPendingJobs.Any(j => j.Id == Id)) return;
        scheduler.Schedule(new JobInfo.Builder(Id, new ComponentName(context, Java.Lang.Class.FromType(typeof(LevelJob))))
            .SetPeriodic((long)TimeSpan.FromHours(1).TotalMilliseconds)!
            .SetRequiredNetworkType(NetworkType.Any)!
            .SetPersisted(true)!
            .Build()!);
    }

    public override bool OnStartJob(JobParameters? job)
    {
        if (MainActivity.IsVisible || !Notifications.Allowed(this)) return false;
        var stop = _stop = new();
        _ = Task.Run(async () =>
        {
            try
            {
                var s = Services.Open();
                foreach (var alert in await new LevelWatcher(s.Data, s.Store, s.Sync, s.Seen).CheckAsync(stop.Token))
                {
                    Notifications.Show(this, alert);
                    s.Seen.Add(alert);
                }
            }
            // Si alguna cosa falla no ha de tancar el programa: es torna a provar d'aquí a una hora.
            catch (Exception e) { Android.Util.Log.Warn("TradingHelper", e.ToString()); }
            finally { if (!stop.IsCancellationRequested) JobFinished(job, false); }
        });
        return true;
    }

    /// <summary>Android demana parar, per exemple perquè s'ha perdut la connexió. Es tornarà a fer a l'hora següent.</summary>
    public override bool OnStopJob(JobParameters? job)
    {
        _stop?.Cancel();
        return false;
    }
}
