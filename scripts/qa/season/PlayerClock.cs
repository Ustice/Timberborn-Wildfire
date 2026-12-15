using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Timberborn.SingletonSystem;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Player builds omit routine per-step logs. Observe the same committed event as
// normal gameplay and write once after the final checkpoint. Never synthesize ticks.
public sealed class PlayerClock(TimberbornFireRuntime runtime) : ILoadableSingleton, IUnloadableSingleton
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly List<(long Update, uint Tick)> steps = new(1024);
    private FieldInfo update;
    private EventInfo completed;

    public void Load()
    {
        if (!File.Exists(Path.Combine(GroveDrill.Directory, "player-package.json"))) return;
        update = typeof(TimberbornFireRuntime).GetField("_gameUpdateId", Private)
            ?? throw new MissingFieldException("Fire update counter unavailable");
        completed = typeof(TimberbornFireRuntime).GetEvent("CompletedFireTick", Private)
            ?? throw new MissingMemberException("Fire completion event unavailable");
        completed.GetAddMethod(true).Invoke(runtime, new object[] { (Action<GpuFireStepResult>)Observe });
    }

    private void Observe(GpuFireStepResult step) => steps.Add(((long)update.GetValue(runtime), step.Tick));

    public void Finish()
    {
        if (completed == null) return;
        using var file = new StreamWriter(Path.Combine(GroveDrill.Directory, "player-dispatch.tsv"));
        foreach (var step in steps) file.WriteLine($"{step.Update}\t{step.Tick}");
    }

    public void Unload()
    {
        completed?.GetRemoveMethod(true).Invoke(runtime, new object[] { (Action<GpuFireStepResult>)Observe });
        completed = null;
        steps.Clear();
    }
}
