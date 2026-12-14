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
    private bool enabled = File.Exists(Path.Combine(GroveDrill.Directory, "watch-smoke-speed"));
    private EntityComponent subject;
    private int elapsed;

    public void Tick()
    {
        if (!enabled) return;
        try
        {
            if (subject is null)
            {
                foreach (var entity in entities.Entities)
                {
                    if (!entity.TryGetComponent(out Beaver _) || !entity.TryGetComponent(out Worker _)) continue;
                    if (entity.GetComponent<BonusManager>().Multiplier("WorkingSpeed") >= .99f) continue;
                    subject = entity;
                    break;
                }
                if (subject is null) return;
            }
            float worker = subject.GetComponent<Worker>().WorkingSpeedMultiplier;
            float bonus = subject.GetComponent<BonusManager>().Multiplier("WorkingSpeed");
            Debug.Log(FormattableString.Invariant($"SMOKE_TICK id={subject.EntityId} elapsed={elapsed} worker={worker:R} bonus={bonus:R}"));
            if (++elapsed == 192) enabled = false;
        }
        catch (Exception e)
        {
            enabled = false;
            Debug.LogError("SEASON failed reading worker speed " + e);
        }
    }
}
