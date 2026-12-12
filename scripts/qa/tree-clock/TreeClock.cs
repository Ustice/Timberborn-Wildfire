using System;
using Bindito.Core;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

[Context("Game")]
public sealed class ClockConfiguration : Configurator
{
    protected override void Configure() => Bind<TreeClock>().AsSingleton();
}

// Development only. Drives speed in a named disposable save, never changes the world.
public sealed class TreeClock(GameLoader loader, SpeedManager speed, ITickService clock)
    : ITickableSingleton, IUpdatableSingleton
{
    private bool Active => loader.LoadedSave?.SaveName == "QA-Clock90-Disposable";
    private TreeFuel tree = new();
    private int trial, steps, ticks, frames, pausedFrames;
    private double elapsed;
    private bool measuring, checkedPause;
    private int pauseStart;
    private readonly System.Diagnostics.Stopwatch timer = new();

    public void UpdateSingleton()
    {
        if (!Active || trial >= 2) return;
        frames++;
        if (measuring)
        {
            if (trial != 0 || checkedPause || steps < 240) return;
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return;
            if (++pausedFrames == 1)
            {
                timer.Stop();
                pauseStart = ticks;
                Debug.Log($"CLOCK hold {ticks} {steps} {tree.Remaining:R}");
            }
            if (pausedFrames >= 90)
            {
                Debug.Log($"CLOCK held {ticks-pauseStart} {steps} {tree.Remaining:R}");
                pausedFrames = 0;
                checkedPause = true;
                speed.ChangeSpeed(1);
                timer.Start();
            }
            return;
        }
        speed.ChangeSpeed(0);
        if (speed.CurrentSpeed != 0 || frames < 60) return;
        if (++pausedFrames == 1)
            Debug.Log($"CLOCK pause {trial} {ticks} {steps} {tree.Remaining:R}");
        if (pausedFrames < 90) return;
        Debug.Log($"CLOCK resume {trial} {ticks} {steps} {tree.Remaining:R}");
        frames = ticks = steps = pausedFrames = 0;
        tree = new TreeFuel();
        elapsed = 0;
        speed.ChangeSpeed(trial == 0 ? 1 : 3);
        timer.Restart();
        measuring = true;
    }

    public void Tick()
    {
        if (!Active || !measuring) return;
        ticks++;
        elapsed += clock.TickIntervalInSeconds;
        while (elapsed + 1e-8 >= TreeFuel.StepSeconds && steps < 720)
        {
            double depth = steps < 240 || steps >= 480 ? 0 : steps < 360 ? .2463977 : 1.29252827;
            tree.Step(depth, steps == 40 ? 1 : 0);
            steps++;
            elapsed -= TreeFuel.StepSeconds;
            if (steps % 20 == 0)
                Debug.Log(FormattableString.Invariant($"CLOCK sample {trial} {steps} {tree.Remaining:R} {tree.Heat:R} {tree.Moisture:R} {tree.Rate:R}"));
        }
        if (steps < 720) return;
        Debug.Log(FormattableString.Invariant($"CLOCK finish {trial} {speed.CurrentSpeed} {clock.TickIntervalInSeconds:R} {ticks} {frames} {timer.Elapsed.TotalSeconds:F3}"));
        measuring = false;
        speed.ChangeSpeed(0);
        trial++;
    }
}
