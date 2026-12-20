#if FAN_TRIAL
using System;
using System.IO;
using System.Linq;
using Timberborn.Buildings;
using Timberborn.CameraSystem;
using Timberborn.SelectionSystem;
using Timberborn.EntitySystem;
using Timberborn.PrioritySystem;
using Timberborn.WorkSystem;
using Timberborn.TimeSystem;
using Timberborn.TemplateSystem;
using Timberborn.MechanicalSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Fan;

namespace Wildfire.Research;

public sealed class FanWatch(DistrictWatch district, EntityRegistry entities, FireSafetyField field,
    TimberbornFireRuntime runtime, SpeedManager speed, EntitySelectionService selection, CameraService camera)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    public bool Active { get; } = File.Exists(FileAt("fan"));
    private SmokeFan fan;
    private string mode;
    private long revision = -1;
    private int frame, step, sample, coast, crossing, outlet;
    private float deadline;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (++frame == 1)
        {
            mode = File.ReadAllText(FileAt("fan"));
            fan = mode == "wheel" ? district.AddFan().GetComponent<SmokeFan>() :
                entities.Entities.Select(e => e.GetComponent<SmokeFan>()).Single(t => t);
            if (!fan) throw new InvalidDataException("No smoke fan");
            var wheel = entities.Entities.Single(e => e.GetComponent<TemplateSpec>()?.TemplateName == "LargePowerWheel.IronTeeth");
            wheel.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
            if (mode == "stop") wheel.GetComponent<PausableBuilding>().Pause();
            selection.Select(fan);
            camera.RestoreState(new CameraState(new Vector3(70.5f, 16, 57), .5f, 6, 39));
            Debug.Log("FAN coverage " + string.Join(",", fan.GetComponent<FanRange>().GetBlocksInRange()));
            Debug.Log("FAN rotor=" + (fan.Transform.Find("#Finished/Rotor") != null));
            speed.ChangeSpeed(mode == "wheel" ? 3 : 1);
            deadline = Time.realtimeSinceStartup + 130;
        }
        if (Time.realtimeSinceStartup > deadline) throw new InvalidDataException("Fan timeout");
        if (frame == 30) FrameWatch.Screenshot(FileAt("wheel.png"));
        if (coast != 0)
        {
            if (++coast == 14) FrameWatch.Screenshot(FileAt("fan.png"));
            if (coast == 36) quit();
            return;
        }
        if (revision == field.Revision) return;
        revision = field.Revision;
        step++;
        var node = fan.GetComponent<MechanicalNode>();
        if (step % 15 == 1) Debug.Log($"FAN step={step} power={fan.Power} input={node.Actuals.PowerInput} efficiency={node.PowerEfficiency}");
        if (mode == "wheel")
        {
            if (fan.Power == 0 || frame < 32) return;
            Debug.Log($"FAN paid step={step} power={fan.Power}");
            checkpoint("ready");
            selection.Unselect();
            camera.RestoreState(new CameraState(new Vector3(70.5f, 16, 56.5f), .45f, 4, 30));
            coast = 1;
            return;
        }
        if (step < 4) return;
        if ((mode == "run") != (fan.Power > 0)) throw new InvalidDataException("Unexpected fan power");
        var data = IncidentWatch.ReadField(field);
        var grid = new FireGrid(data.Width, data.Height, data.Depth);
        var line = new int[7];
        for (int i = 0; i < line.Length; ++i)
        {
            int index = grid.ToIndex(70, 57 + i, 17);
            var gas = WildfireTransportFieldState.Unpack(data.TransportFields[index]);
            line[i] = gas.Smoke;
            if (gas.Smoke > 0 && gas.SmokeContamination != 5) throw new InvalidDataException("Mixed grade");
            if (i < 3) crossing += gas.Smoke;
            else outlet += gas.Smoke;
        }
        Debug.Log($"FAN sample={sample} power={fan.Power} smoke={string.Join(",", line)}");
        if (sample < 12 && sample % 2 == 0)
            for (int x = 69; x <= 71; ++x)
                for (int y = 57; y <= 59; ++y)
                    runtime.RegisterChange(new FireSimChange(grid.ToIndex(x, y, 17), SetSmoke: 3, SetSmokeContamination: 5));
        if (++sample < 16) return;
        Debug.Log($"FAN repeated crossing={crossing} outlet={outlet}");
        checkpoint("after");
        quit();
    }
}
#endif
