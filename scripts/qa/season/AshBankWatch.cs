using System;
using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.TimeSystem;
using Timberborn.TooltipSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

// Compare a pile on a dry bank with one below it. Only the final control
// adds smoke, after the native badtide and the first two panel readings.
internal sealed class AshBankWatch(TimberbornFireRuntime runtime, FireSafetyField field, CameraService camera,
    AshDepositInspector inspector, SpeedManager speed)
{
    private static readonly Vector3Int BankTile = new(36, 46, 5);
    private const int Bank = 36 + 128 * (46 + 128 * 5);
    private const int Channel = 37 + 128 * (46 + 128 * 4);
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private long revision = -1;
    private int sample, washedAt, smokeSteps, pausedFrames;
    private string checkpoint;
    private float deadline;

    internal void Observe(Action<string> save, Action quit, int removed)
    {
        if (sample > 0 && Time.realtimeSinceStartup > deadline)
            throw new TimeoutException("Bank replay did not finish");
        if (checkpoint != null && WaitForPanel(quit)) return;
        if (revision == field.Revision) return;
        revision = field.Revision;
        if (++sample == 1)
        {
            deadline = Time.realtimeSinceStartup + 480;
            save("opening");
            camera.RestoreState(new CameraState(new Vector3(36.5f, 5f, 46.5f), -2.8f, 8, 52));
            foreach (int cell in new[] { Bank, Channel })
                runtime.RegisterChange(new FireSimChange(cell, SetAsh: 1, SetAshContamination: 0));
            speed.ChangeSpeed(1);
            return;
        }

        if (smokeSteps > 0)
        {
            if (++smokeSteps == 9) Pause(save, "fallout");
            return;
        }

        var air = IncidentWatch.ReadField(field).TransportFields;
        Debug.Log($"BANK sample={sample} bank={air[Bank]} river={air[Channel]} removed={removed}");
        if (sample == 5)
        {
            Pause(save, "dry");
            typeof(AshDepositInspector).GetMethod("Inspect", Private).Invoke(inspector, new object[] { BankTile });
        }
        if (removed > 0 && washedAt == 0) washedAt = sample;
        if (washedAt > 0 && sample == washedAt + 40) Pause(save, "after");
        if (sample >= 480) throw new InvalidDataException("Channel did not wash out");
    }

    private void Pause(Action<string> save, string name)
    {
        save(name);
        checkpoint = name;
        pausedFrames = 0;
    }

    // Give the inspector time to lay out its row and release the hover
    // before resuming the game. The same selection must survive both changes.
    private bool WaitForPanel(Action quit)
    {
        if (++pausedFrames == 12)
        {
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, checkpoint + ".png"));
            Hover();
        }
        if (pausedFrames < 20) return true;
        if (checkpoint == "fallout")
        {
            quit();
            return true;
        }
        if (checkpoint == "after")
        {
            runtime.RegisterChange(new FireSimChange(Bank, SetSmoke: 7, SetSmokeContamination: 5));
            smokeSteps = 1;
            speed.ChangeSpeed(1);
        }
        else speed.ChangeSpeed(3);
        checkpoint = null;
        return false;
    }

    private void Hover()
    {
        var panel = (AshDepositPanel)typeof(AshDepositInspector).GetField("_panel", Private).GetValue(inspector);
        var root = (VisualElement)typeof(AshDepositPanel).GetProperty("Root", Private).GetValue(panel);
        var row = root.Q("Fragments")[0];
        var tips = (ITooltipRegistrar)typeof(AshDepositPanel).GetField("_tips", Private).GetValue(panel);
        var (enabled, text) = TooltipProbe.Hover(row, tips);
        Debug.Log($"HINT picked=True enabled={enabled} good={row.Q<Label>("Name").text} tip={text}");
    }
}
