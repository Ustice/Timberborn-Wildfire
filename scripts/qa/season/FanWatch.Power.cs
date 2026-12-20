#if FAN_TRIAL
using System;
using System.IO;
using Timberborn.Buildings;
using Timberborn.Coordinates;
using Timberborn.MechanicalSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fan;

namespace Wildfire.Research;

public sealed partial class FanWatch
{
    private PausableBuilding drive;
    private int startingCredit, held, suppliedAt;

    private SmokeFan BuildStreet()
    {
        district.ClearPlot("Kohlrabi", 69, 55, 5, 3);
        district.ClearPlot("Kohlrabi", 69, 58, 4, 1);
        for (int x = 69; x <= 72; x++) district.AddBlock("Path", new Vector3Int(x, 58, 16));
        district.AddBlock("Path", new Vector3Int(70, 57, 16));
        district.AddBlock("LargePowerWheel.IronTeeth", new Vector3Int(73, 57, 16), Orientation.Cw180);
        if (mode == "share")
        {
            // The Numbercruncher's four corners are empty at all heights.
            // Fit the fan into the NE corner to share its wheel and keep the same outlet.
            district.ClearPlot("Kohlrabi", 68, 53, 2, 1);
            district.ClearPlot("Kohlrabi", 67, 54, 4, 1);
            district.ClearPlot("Kohlrabi", 67, 55, 2, 1);
            district.ClearPlot("Kohlrabi", 68, 56, 1, 1);
            district.AddBlock("Numbercruncher.IronTeeth", new Vector3Int(67, 53, 16));
        }
        return district.AddBlock("Wildfire.SmokeFan.IronTeeth", new Vector3Int(70, 56, 16)).GetComponent<SmokeFan>();
    }

    // Never set the power level or the saved credit. Let a working wheel
    // and the native 600 HP consumer establish the shortage on their own.
    private void WatchSharedShaft(MechanicalNode node, Action<string> checkpoint, Action quit)
    {
        int credit = fan.Draft.Remainder;
        if (drive.Paused)
        {
            if (fan.Power != 0 || credit != startingCredit)
                throw new InvalidDataException("Fan advanced while the wheel was paused");
            if (++held != 4) return;
            Debug.Log($"FAN held={held} credit={credit} power={fan.Power}");
            if (mode == "resume") drive.Resume();
            else
            {
                checkpoint("partial");
                quit();
            }
            return;
        }
        if (fan.Power == 0 && suppliedAt == 0) return;
        if (node.Graph.PowerSupply != 300 || node.Graph.PowerDemand != 650 || fan.Power != 462)
            throw new InvalidDataException("The Numbercruncher and fan must share one 300 HP wheel");
        if (suppliedAt == 0)
        {
            TraceOutlet();
            var data = IncidentWatch.ReadField(field);
            var p = air[0];
            int index = new FireGrid(data.Width, data.Height, data.Depth).ToIndex(p.x, p.y, p.z);
            if (WildfireTransportFieldState.Unpack(data.TransportFields[index]).Smoke != 0)
                throw new InvalidDataException("Expected a clear intake");
            runtime.RegisterChange(new FireSimChange(index, SetSmoke: 6, SetSmokeContamination: 5));
            suppliedAt = step;
            return;
        }
        if (credit == startingCredit && step - suppliedAt <= 10) return;
        if (credit != (startingCredit + 2 * fan.Power) % FanDraft.FullPower)
            throw new InvalidDataException("Expected exactly one fractional advance");
        Debug.Log($"FAN shared supply={node.Graph.PowerSupply} demand={node.Graph.PowerDemand} power={fan.Power} " +
            $"before={startingCredit} after={credit}");
        if (mode == "share")
        {
            startingCredit = credit;
            drive.Pause();
            return;
        }
        checkpoint("after");
        quit();
    }
}
#endif
