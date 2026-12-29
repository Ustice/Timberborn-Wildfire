#if FAN_TRIAL
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.CameraSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Fan;

namespace Wildfire.Research;

public sealed partial class FanWatch
{
    private Toggle CheckDirection(bool upward)
    {
        var toggle = (Toggle)typeof(FanFragment).GetField("_updraft", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(panel);
        if (toggle.panel == null || toggle.worldBound.height <= 0 || toggle.value != upward || fan.Updraft != upward)
            throw new InvalidDataException("Selected fan and updraft control disagree");

        // Day 216 has six clear native layers up to the terrain ceiling.
        int count = fan.GetComponent<FanRange>().Trace(air);
        if (count != (upward ? 6 : 5) || fan.GetComponent<FanOutletMarker>().Outlet != air[count - 1])
            throw new InvalidDataException("Wrong fan reach or outlet marker");
        for (int i = 0; i < count; ++i)
            if (air[i] != new Vector3Int(70, 57, 17) + (upward ? Vector3Int.forward : Vector3Int.up) * i)
                throw new InvalidDataException("Unexpected fan direction");
        return toggle;
    }

    private void ObserveDirection(Action<string> checkpoint, Action quit)
    {
        bool setup = mode == "updraft";
        bool upward = mode != "reload-level";
        if (++frame == 1)
        {
            fan = entities.Entities.Select(e => e.GetComponent<SmokeFan>()).Single(f => f);
            selection.Select(fan);
            camera.RestoreState(new CameraState(new Vector3(70.5f, 18, 57), .55f, 11, 35));
            deadline = Time.realtimeSinceStartup + 90;
        }
        if (Time.realtimeSinceStartup > deadline) throw new InvalidDataException("Fan direction timeout");
        // Both forks load the same vertical save. Turn only the control back
        // along the street while paused, allowing the outlet marker to refresh.
        if (frame == 40) CheckDirection(!setup).value = upward;
        if (frame == 90)
        {
            CheckDirection(upward);
            FrameWatch.Screenshot(FileAt("direction.png"));
        }
        if (frame < 95) return;
        if (setup)
        {
            checkpoint("vertical");
            quit();
            return;
        }
        if (frame == 95) speed.ChangeSpeed(1);
        if (clock.CompletedSteps == 0 || revision == clock.CompletedSteps) return;
        revision = clock.CompletedSteps;
        if (step == 0 && fan.Power != FanDraft.FullPower) return;
        RecordDirection(upward);
        if (++step < 32) return;
        checkpoint("after");
        quit();
    }

    private void RecordDirection(bool upward)
    {
        if (fan.Power != FanDraft.FullPower || fan.Updraft != upward)
            throw new InvalidDataException("Fan drive changed during plume");
        var data = IncidentWatch.ReadField(field);
        var grid = new FireGrid(data.Width, data.Height, data.Depth);
        // Wind carries smoke off the fan axis before the next committed read.
        int street = 0, above = 0;
        for (int x = 66; x <= 74; x++)
        for (int y = 53; y <= 61; y++)
        for (int z = 17; z <= 22; z++)
        {
            var gas = WildfireTransportFieldState.Unpack(data.TransportFields[grid.ToIndex(x, y, z)]);
            if (gas.Smoke == 0) continue;
            if (gas.SmokeContamination != 5) throw new InvalidDataException("Unexpected smoke grade");
            if (z == 17) street += gas.Smoke;
            else above += gas.Smoke;
        }
        bool pulse = step % 8 == 2;
        if (pulse) Emit(data, air[0], 7, 5);
        Debug.Log($"FAN plume={step} tick={clock.LastTick} emitted={(pulse ? 7 : 0)} street={street} above={above}");
    }
}
#endif
