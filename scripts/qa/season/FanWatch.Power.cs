#if FAN_TRIAL
using System;
using System.IO;
using System.Linq;
using Timberborn.EnterableSystem;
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
    private MechanicalNode load;
    private int startingCredit, held, suppliedAt, supply, steady;

    private SmokeFan BuildStreet()
    {
        district.ClearPlot("Kohlrabi", 69, 55, 5, 3);
        district.ClearPlot("Kohlrabi", 69, 58, 4, 1);
        for (int x = 69; x <= 72; x++) district.AddBlock("Path", new Vector3Int(x, 58, 16));
        district.AddBlock(mode == "blocked" ? "Wildfire.SmokeFan.IronTeeth" : "Path", new Vector3Int(70, 57, 16));
        district.AddBlock("LargePowerWheel.IronTeeth", new Vector3Int(73, 57, 16), Orientation.Cw180);
        if (mode is "share" or "wire")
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
    // and the native Numbercruncher establish the shortage on their own.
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
        if (fan.Power == 0 && suppliedAt == 0) { steady = 0; return; }
        var wheel = drive.GetComponent<MechanicalNode>();
        var graph = node.Graph;
        int input = node.Actuals.PowerInput;
        int demand = load.Actuals.PowerInput;
        if (graph == null || graph != wheel.Graph || graph != load.Graph)
            throw new InvalidDataException("Wheel and both consumers must share one shaft");
        if (graph.PowerSupply <= 0 || wheel.Actuals.PowerOutput != graph.PowerSupply ||
            Math.Round(graph.PowerEfficiency * graph.PowerDemand) != graph.PowerSupply ||
            input != 50 || demand != 500 || graph.PowerDemand != input + demand || graph.PowerDemand <= graph.PowerSupply)
            throw new InvalidDataException($"Unexpected network supply={graph.PowerSupply} efficiency={graph.PowerEfficiency:R} " +
                $"output={wheel.Actuals.PowerOutput} demand={graph.PowerDemand} fan={input} load={demand}");
        int expected = (int)Math.Round((double)graph.PowerSupply * FanDraft.FullPower / graph.PowerDemand);
        if (fan.Power != expected)
            throw new InvalidDataException($"Expected {expected} thousandths of rated fan power, got {fan.Power}");
        // Several identical readings can occur between worker arrivals.
        // The wheel starts producing as soon as the first beaver gets inside.
        int inside = drive.GetComponent<Enterable>().EnterersInside.Count();
        if (suppliedAt == 0)
        {
            if (inside != 4) { steady = 0; return; }
            if (credit != startingCredit) throw new InvalidDataException("Fan moved before the test plume");
            if (supply != graph.PowerSupply) { supply = graph.PowerSupply; steady = 0; }
            if (++steady < 8 || 2 * fan.Power % FanDraft.FullPower == 0) return;
            TraceOutlet();
            Emit(IncidentWatch.ReadField(field), UpwindSource, 5, 5);
            suppliedAt = step;
            return;
        }
        if (inside != 4 || graph.PowerSupply != supply)
            throw new InvalidDataException($"Wheel changed during the stroke, crew={inside} supply={supply}->{graph.PowerSupply}");
        // A crosswind can lift the entire parcel over the air stream.
        // Retry only once the previous five-band dose has dispersed.
        if (credit == startingCredit && step - suppliedAt <= 30)
        {
            int elapsed = step - suppliedAt;
            if (elapsed < 30 && elapsed % 5 == 0)
                Emit(IncidentWatch.ReadField(field), UpwindSource, 5, 5);
            return;
        }
        if (credit != (startingCredit + 2 * fan.Power) % FanDraft.FullPower)
            throw new InvalidDataException("Expected exactly one fractional advance");
        Debug.Log($"FAN shared supply={graph.PowerSupply} demand={graph.PowerDemand} fan={input} load={demand} power={fan.Power} " +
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
