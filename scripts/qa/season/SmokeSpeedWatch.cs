using System;
using System.IO;
using Timberborn.Beavers;
using Timberborn.BonusSystem;
using Timberborn.EntitySystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.WorkSystem;
using UnityEngine;

namespace Wildfire.Research;

// Private tainted-grove audit. Follow the first slowed adult independently
// of the smoke adapter, including the native ticks between fire steps.
public sealed class SmokeSpeedWatch(EntityRegistry entities) : ITickableSingleton, ILateTickable
{
    private readonly string watch = ReadWatch();
    private EntityComponent subject;
    private int elapsed;

    private static string ReadWatch()
    {
        string path = Path.Combine(GroveDrill.Directory, "watch-smoke-speed");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private EntityComponent FindWorker()
    {
        // A restart names the saved resident so the first tick is visible
        // even if the penalty has not been re-applied yet.
        if (Guid.TryParse(watch, out var saved)) return entities.GetEntity(saved);
        foreach (var entity in entities.Entities)
        {
            if (!entity.TryGetComponent(out Beaver _) || !entity.TryGetComponent(out Worker _)) continue;
            if (entity.GetComponent<BonusManager>().Multiplier("WorkingSpeed") < .99f) return entity;
        }
        return null;
    }

    public void Tick()
    {
        if (watch is null || elapsed >= 192) return;
        try
        {
            subject ??= FindWorker();
            if (subject is null) return;
            float worker = subject.GetComponent<Worker>().WorkingSpeedMultiplier;
            float bonus = subject.GetComponent<BonusManager>().Multiplier("WorkingSpeed");
            Debug.Log(FormattableString.Invariant($"SMOKE_TICK id={subject.EntityId} elapsed={elapsed} worker={worker:R} bonus={bonus:R}"));
            elapsed++;
        }
        catch (Exception e)
        {
            elapsed = 192;
            Debug.LogError("SEASON failed reading worker speed " + e);
        }
    }
}
