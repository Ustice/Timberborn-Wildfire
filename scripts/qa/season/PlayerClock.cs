using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Timberborn.BehaviorSystem;
using Timberborn.EntitySystem;
using Timberborn.Navigation;
using Timberborn.SingletonSystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Player builds omit routine per-step logs. Observe the same committed event as
// normal gameplay and write once after the final checkpoint. Never synthesize ticks.
public sealed class PlayerClock(TimberbornFireRuntime runtime, FireSafetyField field,
    ITimberbornWindProvider wind, WarehouseGate gate, IdleFireWatch idle, EntityRegistry entities,
    INavigationService navigation) : ILoadableSingleton, IUnloadableSingleton
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly List<(long Update, uint Tick)> steps = new(1024);
    private List<(uint Tick, FireSimWind Wind)> windSamples;
    private FieldInfo update;
    private EventInfo completed;
    private CoolingWatch cooling;
    private TrafficWatch traffic;
    private SmokeStepWatch smoke;
    private bool observingPost;

    public void Load()
    {
        if (!File.Exists(Path.Combine(GroveDrill.Directory, "player-package.json"))) return;
        observingPost = File.Exists(Path.Combine(GroveDrill.Directory, "waterfalls-post"));
        bool district = File.Exists(Path.Combine(GroveDrill.Directory, "factory-day")) ||
            File.Exists(Path.Combine(GroveDrill.Directory, "warehouse"));
        if (observingPost || district || File.Exists(Path.Combine(GroveDrill.Directory, "fan")) ||
            File.Exists(Path.Combine(GroveDrill.Directory, "mist"))) windSamples = new(512);
        if (district || File.Exists(Path.Combine(GroveDrill.Directory, "bakery")) ||
            File.Exists(Path.Combine(GroveDrill.Directory, "cooling")) ||
            File.Exists(Path.Combine(GroveDrill.Directory, "warden-shift"))) cooling = new CoolingWatch(field);
        string trafficMode = Path.Combine(GroveDrill.Directory, "traffic");
        if (File.Exists(trafficMode))
            traffic = new TrafficWatch(entities, field,
                File.ReadAllText(trafficMode) == "bypass" ? new TrafficBypass(navigation) : null);
        if (SmokeSpeedWatch.IsRestart) smoke = new SmokeStepWatch(runtime);
        update = typeof(TimberbornFireRuntime).GetField("_gameUpdateId", Private)
            ?? throw new MissingFieldException("Fire update counter unavailable");
        completed = typeof(TimberbornFireRuntime).GetEvent("CompletedFireTick", Private)
            ?? throw new MissingMemberException("Fire completion event unavailable");
        completed.GetAddMethod(true).Invoke(runtime, new object[] { (Action<GpuFireStepResult>)Observe });
    }

    internal event Action<uint> Committed;

    private void Observe(GpuFireStepResult step)
    {
        steps.Add(((long)update.GetValue(runtime), step.Tick));
        windSamples?.Add((step.Tick, wind.CurrentWind.Normalized()));
        cooling?.Observe(step.Tick);
        smoke?.Observe(step.Tick);
        gate.Observe(step.Tick);
        traffic?.Observe(step.Tick);
        Committed?.Invoke(step.Tick);
        if (idle.Active) idle.OnFireStep(step.Tick);
        if (observingPost) UnityEngine.Debug.Log($"WATERFALLS settled={step.Tick}");
    }

    internal int CompletedSteps => steps.Count;
    internal int TrafficIndex(BehaviorManager resident) => traffic?.IndexOf(resident) ?? -1;
    internal uint LastTick => steps.Count > 0 ? steps[steps.Count - 1].Tick
        : throw new InvalidOperationException("No completed player step");

    public void Finish()
    {
        if (completed == null) return;
        cooling?.Finish();
        traffic?.Finish();
        if (windSamples != null)
        {
            using var trace = new StreamWriter(Path.Combine(GroveDrill.Directory, "wind.tsv"));
            foreach (var (tick, sample) in windSamples)
                trace.WriteLine(FormattableString.Invariant(
                    $"{tick}\t{sample.DirectionX:R}\t{sample.DirectionY:R}\t{sample.Strength:R}"));
        }
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "player-dispatch.tsv"));
        foreach (var step in steps) file.WriteLine($"{step.Update}\t{step.Tick}");
    }

    public void Unload()
    {
        completed?.GetRemoveMethod(true).Invoke(runtime, new object[] { (Action<GpuFireStepResult>)Observe });
        completed = null;
        Committed = null;
        cooling = null;
        traffic = null;
        windSamples = null;
        steps.Clear();
    }
}
