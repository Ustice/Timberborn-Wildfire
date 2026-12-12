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
    private string ground;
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
            saver.GetSingleton(Section).Set(Incident,payload);
            Debug.Log($"GROVE incident captured in Save at {grove.Tick} ms={timer.Elapsed.TotalMilliseconds:F3}");
            return;
        }
        if (loadedOutlet!=null) saver.GetSingleton(Section).Set(Outlet,loadedOutlet);
        if (loadedIncident!=null) saver.GetSingleton(Section).Set(Incident,loadedIncident);
        if (ground!=null) saver.GetSingleton(Section).Set(Ground,ground);
        if (scars!=null) saver.GetSingleton(Section).Set(Scars,scars);
        if (pending!=null) saver.GetSingleton(Section).Set(Payload,pending);
    }

    private void ExportCheckpoint()
    {
        ticker.FinishFullTick();
        if (trial.SaveIncident)
        {
            if (grove.Tick!=trial.IncidentStep) throw new InvalidOperationException("Incident moved before export");
            captureIncident=true;
            try { WriteArchive("incident.timber"); }
            finally { captureIncident=false; }
            Finish();
            return;
        }
        if (pending==null || grove.Tick!=trial.Checkpoint)
            throw new InvalidOperationException("Grove moved before export");
        WriteArchive("checkpoint.timber");
        Finish();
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
