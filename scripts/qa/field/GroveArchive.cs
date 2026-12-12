using System;
using System.IO;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Wildfire.Research;

public sealed partial class GroveProbe
{
    private static readonly SingletonKey Section = new("WildfireGroveResearch");
    private static readonly PropertyKey<string> Payload = new("PacedDryV1");
    private static readonly PropertyKey<string> Ground = new("GroundAshV1");
    private static readonly PropertyKey<string> BurnPlan = new("BurnPlanV1");
    private string ground,loadedPlan;
    private static readonly PropertyKey<string> Scars = new("LivingScarsV1");
    private static readonly PropertyKey<string> Incident = new("LivingWindV1");
    private static readonly PropertyKey<string> Outlet = new("PaidOutletV1");
    private string pending, scars, loadedIncident, loadedOutlet;
    private GroveIncident incident;
    private bool captureIncident;
    private bool exportQueued;

    public void Load()
    {
        if (IsTrial &&
            saves.TryGetSingleton(Section, out var state))
        {
            if (state.Has(BurnPlan)) loadedPlan=state.Get(BurnPlan);
            if (state.Has(Payload)) pending=state.Get(Payload);
            if (state.Has(Ground)) ground=state.Get(Ground);
            if (state.Has(Scars)) scars=state.Get(Scars);
            if (state.Has(Incident)) loadedIncident=state.Get(Incident);
            if (state.Has(Outlet)) loadedOutlet=state.Get(Outlet);
        }
    }

    public void Save(ISingletonSaver saver)
    {
        // This disposable export exercises capture in the host serializer.
        // The incident refuses to call the GPU outside the owner thread.
        if (captureIncident)
        {
            var timer=Stopwatch.StartNew();
            string gate=null;
            if (trial.Sensor)
            {
                if (!supplied) throw new InvalidOperationException("Cannot export an unpaid flood");
                gate=PaidOutlet.Capture(tank.Id,releaseTrialStart,drainDelay,grove.Tick);
            }
            string payload=incident.Capture(site.Owners,grove.Capture,site.PriorDead);
            if (gate!=null) saver.GetSingleton(Section).Set(Outlet,gate);
            if (trial.PlanIgnition || trial.Continuing)
                saver.GetSingleton(Section).Set(BurnPlan,trial.EncodeBurnPlan());
            else if (trial.Routes!=null && grove.Tick==3200 && irrigation.SpentAndDry() && DryForest())
            {
                saver.GetSingleton(Section).Set(BurnPlan,GroveTrial.DryCrewPlan);
                Debug.Log("GROVE crew finished on dry ground");
            }
            saver.GetSingleton(Section).Set(Incident,payload);
            Debug.Log($"GROVE incident captured in Save at {grove.Tick} ms={timer.Elapsed.TotalMilliseconds:F3}");
            return;
        }
        if (loadedPlan!=null) saver.GetSingleton(Section).Set(BurnPlan,loadedPlan);
        if (loadedOutlet!=null) saver.GetSingleton(Section).Set(Outlet,loadedOutlet);
        if (loadedIncident!=null) saver.GetSingleton(Section).Set(Incident,loadedIncident);
        if (ground!=null) saver.GetSingleton(Section).Set(Ground,ground);
        if (scars!=null) saver.GetSingleton(Section).Set(Scars,scars);
        if (pending!=null) saver.GetSingleton(Section).Set(Payload,pending);
    }

    private void ExportCheckpoint()
    {
        ticker.FinishFullTick();
#if RUNNER_DRILL
        if (trial.SaveBucket)
        {
            if (grove.Tick!=GroveTrial.BucketStep || !runner.Loaded)
                throw new InvalidDataException("Expected a worker carrying water at the snapshot");
            captureIncident=true;
            try { WriteArchive("bucket.timber"); }
            finally { captureIncident=false; }
            active=true;
            speed.ChangeSpeed(3);
            return;
        }
#endif
        if (trial.SaveIncident)
        {
            if (grove.Tick!=trial.IncidentStep) throw new InvalidOperationException("Incident moved before export");
            WriteIncident();
            Finish();
            return;
        }
        if (pending==null || grove.Tick!=trial.Checkpoint)
            throw new InvalidOperationException("Grove moved before export");
        WriteArchive("checkpoint.timber");
        Finish();
    }

    private void WriteIncident()
    {
        captureIncident=true;
        try { WriteArchive("incident.timber"); }
        finally { captureIncident=false; }
    }

    private bool DryForest()
    {
        for (int i=0;i<grove.Extent.Count;i++)
        {
            var tree=grove.Fuel[i];
            if (tree==null || tree.Remaining<=0) continue;
            var p=site.Position(i);
            if (water.WaterDepth(p)>0 || (!site.PriorDead[i] && moisture.SoilIsMoist(p))) return false;
        }
        return true;
    }

    private void ExportForestResult()
    {
        for (int i=0;i<grove.Extent.Count;i++)
        {
            if (!(grove.Fuel[i]?.Rate>0)) continue;
            // A snapshot of fuel alone would extinguish the remaining trees.
            incident=new GroveIncident(trial.Recording,trial.OffsetTicks,true);
            WriteIncident();
            return;
        }
        ExportDamage();
    }

    private void ExportDamage()
    {
        if (trial.Mortality && trial.ExportScars)
            scars=site.CaptureScars(grove.Fuel);
        if (ash!=null && scars!=null)
        {
            if (ground!=null) throw new InvalidOperationException("Cannot overwrite prior deposits");
            ground=ash.Capture(grove.Tick).Encode();
        }
        WriteArchive("aftermath.timber");
    }

    private void WriteArchive(string name)
    {
        string target=Path.Combine(path,name);
        using (var stream=new FileStream(target+".partial",FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            gameSaver.SaveWithoutFinishingTick(stream);
        File.Move(target+".partial",target);
        Debug.Log($"GROVE exported at {grove.Tick}");
    }
}
