using System;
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

// Three upper cells sit directly over the lower river. Leave all water,
// buildings, pumps and flow alone. Only the original run deposits ash.
public sealed class RunoffWatch(TimberbornFireRuntime runtime, FireSafetyField field,
    TimberbornNativeAshWashout washout, SpeedManager speed, CameraService camera, AshDepositInspector inspector)
{
    private static string Marker => Path.Combine(GroveDrill.Directory, "runoff");
    private readonly AshBankWatch bank = File.Exists(Marker) && File.ReadAllText(Marker) == "bank"
        ? new AshBankWatch(runtime, field, camera, inspector, speed) : null;
    public bool Active { get; } = File.Exists(Marker);
    private long revision = -1;
    private float deadline;
    private int step, removed, settled;
    private bool resume;

    private T Read<T>(string name) =>
        (T)(typeof(TimberbornNativeAshWashout).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(washout) ?? throw new InvalidDataException("Missing washout observation " + name));

    public void Observe(Action<string> save, Action quit)
    {
        if (bank != null)
        {
            bank.Observe(save, quit, Read<int>("_removed"));
            return;
        }
        if (step > 0 && Time.realtimeSinceStartup > deadline) throw new TimeoutException("Runoff did not advance");
        if (revision == field.Revision) return;
        revision = field.Revision;
        if (step++ == 0)
        {
            deadline = Time.realtimeSinceStartup + 75;
            resume = File.ReadAllText(Marker) == "resume";
            if (resume) save("restored");
            else
            {
                var grid = new FireGrid(128, 128, 33);
                runtime.RegisterChange(new FireSimChange(grid.ToIndex(67, 59, 14), SetAsh: 2, SetAshContamination: 5));
                runtime.RegisterChange(new FireSimChange(grid.ToIndex(67, 60, 14), SetAsh: 1, SetAshContamination: 0));
                runtime.RegisterChange(new FireSimChange(grid.ToIndex(68, 61, 14), SetAsh: 3, SetAshContamination: 7));
            }
            speed.ChangeSpeed(1);
            return;
        }
        if (step > 45) throw new InvalidDataException("Runoff did not finish");
        int total = Read<int>("_removed");
        if (total != removed)
        {
            removed = total;
            int count = total + (resume ? 2 : 0);
            float volume = Read<float>("_taintVolume");
            Debug.Log(FormattableString.Invariant($"RUNOFF count={count} volume={volume:R}"));
            save("removed-" + count);
            speed.ChangeSpeed(1);
        }
        if (total == (resume ? 4 : 6) && ++settled == 6)
        {
            save("settled");
            quit();
        }
    }
}
