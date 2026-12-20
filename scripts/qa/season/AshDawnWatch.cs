using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Save between the day-change decision and the next transport step.
// Run the field forward both here and from that same save after restart.
public sealed class AshDawnWatch(TimberbornFireRuntime runtime, FireSafetyField field,
    IDayNightCycle clock, CameraService camera, SpeedManager speed)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    public bool Active { get; } = File.Exists(FileAt("ash-dawn"));
    private bool started, last;
    private TimberbornAshFieldService ash;
    private const int Clean = 271039, Tainted = 271042, Worked = 271296;
    private IDictionary due;
    private long queued = -1;
    private int frames;
    private long startRevision;
    private bool photographed;
    private float deadline;

    private static object Read(object target, string name) =>
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(target)
        ?? throw new InvalidDataException("Missing decay observation " + name);

    public void Observe(Action<string> save, Action quit)
    {
        if (!started)
        {
            started = true;
            startRevision = field.Revision;
            deadline = Time.realtimeSinceStartup + 100;
            var mode = File.ReadAllText(FileAt("ash-dawn"));
            last = mode is "last" or "last-resume";
            ash = (TimberbornAshFieldService)Read(runtime, "_ashFieldService");
            due = (IDictionary)Read(ash, "_pendingDecayDays");
            if (mode is "resume" or "last-resume")
            {
                CheckPending();
                queued = field.Revision;
                save("restored");
            }
            else if (last)
            {
                if (clock.DayNumber != 221 || due.Count != 0) throw new InvalidDataException("Wrong eve of final decay");
                CheckGrowth(true);
            }
            else
            {
                if (clock.DayNumber != 220 || due.Count != 0) throw new InvalidDataException("Unexpected initial day or decay");
                // Two fresh deposits flank the farm. Leave the farmer's paid tile untouched.
                var grid = new FireGrid(128, 128, 33);
                runtime.RegisterChange(new FireSimChange(grid.ToIndex(63, 69, 16), SetAsh: 3, SetAshContamination: 0));
                runtime.RegisterChange(new FireSimChange(grid.ToIndex(66, 69, 16), SetAsh: 3, SetAshContamination: 5));
            }
            camera.RestoreState(new CameraState(new Vector3(65, 16, 70.5f), -5, 3, 65));
            speed.ChangeSpeed(1);
            return;
        }
        if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Missing ash day transition");
        if (queued < 0)
        {
            if (!photographed && field.Revision >= startRevision + 4 && clock.DayNumber == 220)
            {
                FrameWatch.Screenshot(FileAt("night.png"));
                photographed = true;
            }
            if (due.Count == 0) return;
            CheckPending();
            queued = field.Revision;
            save("queued");
            speed.ChangeSpeed(1);
            return;
        }
        if (last)
        {
            if (field.Revision == queued) return;
            if (due.Count != 0) throw new InvalidDataException("Pending after final decay");
            var elapsed = field.Revision - queued;
            if (elapsed is 1 or 5 or 30 or 90)
            {
                if (elapsed <= frames) return;
                frames = (int)elapsed;
                if (elapsed is 1 or 30) CheckGrowth(false);
                if (elapsed == 90) CheckGrowth(false, renewed: true);
                save("soil-" + elapsed);
                if (elapsed == 90) quit();
                else speed.ChangeSpeed(3);
            }
            return;
        }
        if (field.Revision < queued + 5) return;
        if (due.Count != 0) throw new InvalidDataException("Unsettled ash removal");
        if (++frames == 1) save("settled");
        if (frames == 18) FrameWatch.Screenshot(FileAt("field.png"));
        if (frames == 38) quit();
    }

    private void CheckGrowth(bool active, bool renewed = false)
    {
        foreach (int tile in new[] { Clean, Tainted, Worked })
        {
            bool present = active || (renewed && tile == Worked);
            if (ash.TryGetEntry(tile, out var entry) != present)
                throw new InvalidDataException($"Unexpected ash at {tile}");
            float expected = present && tile != Tainted ? 1f + .1f / 3 : 1f;
            if (Math.Abs(entry.GrowthMultiplier() - expected) > .00001f)
                throw new InvalidDataException($"Wrong growth at {tile}");
        }
    }

    private void CheckPending()
    {
        if (last)
        {
            if (clock.DayNumber != 222 || due.Count != 3 || !due.Contains(Clean) || !due.Contains(Tainted) || !due.Contains(Worked))
                throw new InvalidDataException($"Missing final decay on day {clock.DayNumber} count={due.Count}");
            CheckGrowth(true);
            return;
        }
        if (clock.DayNumber != 221 || due.Count != 2 || !due.Contains(269120) || !due.Contains(269121))
            throw new InvalidDataException($"Unexpected queued decay on day {clock.DayNumber} count={due.Count}");
    }
}
