using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;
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
    private bool started;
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
            deadline = Time.realtimeSinceStartup + 60;
            due = (IDictionary)Read(Read(runtime, "_ashFieldService"), "_pendingDecayDays");
            if (File.ReadAllText(FileAt("ash-dawn")) == "resume")
            {
                CheckPending();
                queued = field.Revision;
                save("restored");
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
        if (field.Revision < queued + 5) return;
        if (due.Count != 0) throw new InvalidDataException("Unsettled ash removal");
        if (++frames == 1) save("settled");
        if (frames == 18) FrameWatch.Screenshot(FileAt("field.png"));
        if (frames == 38) quit();
    }

    private void CheckPending()
    {
        if (clock.DayNumber != 221 || due.Count != 2 || !due.Contains(269120) || !due.Contains(269121))
            throw new InvalidDataException($"Unexpected queued decay on day {clock.DayNumber} count={due.Count}");
    }
}
