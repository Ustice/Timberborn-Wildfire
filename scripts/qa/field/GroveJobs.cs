using System.IO;

namespace Wildfire.Research;

public sealed partial class GroveProbe
{
#if RUNNER_DRILL
    private RunnerDuty runner;
    private WatchPanel panel;
    private bool requested;
    private bool ChooseWatch()
    {
        if (!panel) return false;
        if (!panel.Started)
        {
            speed.ChangeSpeed(0);
            if (trial.ResumeBucket) view.Present(0,clock.TickIntervalInSeconds);
            if (frames==85) UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(path,"plan.png"));
            return true;
        }
        if (!requested)
        {
            requested=true;
            selection.Unselect();
            active=true;
            speed.ChangeSpeed(3);
        }
        return false;
    }
#endif
    private GroveRecovery recovery;
    private bool recovered;
    private GroveClearing clearing;

    private void PrepareJobs()
    {
        if (trial.Traffic) traffic=new GroveTraffic(path,population,entities,site);
        if (trial.ClearTiles is { Length: >0 }) clearing=new GroveClearing(cutting,entities,site,trial.ClearTiles,trial.PreparationTicks);
#if RUNNER_DRILL
        if (!trial.Runner || trial.Irrigation) throw new InvalidDataException("Wrong runner fixture");
        // The copy starts close to the end of a shift. Leave employment,
        // working hours and personal needs alone and wait until morning.
        waiting=trial.ResumeBucket ? 0 : RunnerDuty.Preparation(trial);
        runner=RunnerDuty.Prepare(entities,site,service,cutting,grove.Fuel,trial);
        if (trial.Demolition)
        {
            if (!IsTrial) throw new InvalidDataException("Expected a disposable drill");
            runner.Removal=new RunnerTankRemoval(entities,entityService);
        }
        if (trial.Watch)
        {
            panel=new UnityEngine.GameObject("Wildfire watch").AddComponent<WatchPanel>();
            panel.Configure(runner,waiting,trial);
        }
#endif
    }

    // The game can run to a weather window or the next shift before
    // the first fire step. Keep the original cohort and fuel fixed.
    private bool WaitingForStart()
    {
        if (waiting==0) return false;
        waiting--;
#if RUNNER_DRILL
        // Designate the pine(s) at the same time in both trials. No forced
        // assignment, inventory edit, or hold on the lumberjack.
        if (trial.Pair && !trial.Backup && waiting==51) runner.MarkEarly();
        if (panel) panel.Observe(site,grove.Fuel,waiting,0,0,false);
        if (waiting==0) UnityEngine.Debug.Log($"RUNNER prepared {RunnerDuty.Preparation(trial)}");
#else
        if (waiting==0) UnityEngine.Debug.Log($"GROVE waited {trial.OffsetTicks}");
#endif
        return true;
    }

    private void EndClearing()
    {
        clearing?.Dispose();
        clearing=null;
    }
}
