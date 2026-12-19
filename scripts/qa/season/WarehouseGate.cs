using System;
using System.IO;
using System.Linq;
using Timberborn.Automation;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.WaterBuildings;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Timberborn.Automation;

namespace Wildfire.Research;

// The warehouse entrance and its public road stay in service. After setup the
// native circuit or a single manual command controls the gate. Timberborn moves the water.
public sealed class WarehouseGate(IThreadSafeWaterMap water, IWaterService liquid, DistrictWatch district,
    EntityRegistry entities)
{
    private static readonly Vector3Int Paper = new(92, 73, 5);
    private static readonly Vector3Int Road = Paper + Vector3Int.up;
    private static readonly Vector3Int Outlet = Road + Vector3Int.up;
    private static readonly Vector3Int Pond = Outlet + Vector3Int.up;
    private HeatSensor sensor;
    private Floodgate gate;
    private bool active;
    private Action<string> saveFlow;
    private bool release;
    private int openAfter;
    private long observed;
    private double ignitionTime;

    private static int ManualStep(string mode) => mode switch
    {
        "paper-open-9" => 9,
        "paper-open-12" => 12,
        "paper-open-15" => 15,
        _ => 0
    };

    internal static bool Enabled(string mode) => mode is "paper-gate" or "paper-closed" or "paper-sill" or "paper-flow"
        or "paper-trickle" or "paper-unit" or "paper-double" || ManualStep(mode) > 0;

    internal void Prepare(string mode, Action<string> save)
    {
        BlockObject Build(string name, Vector3Int site) => district.AddBlock(name + ".Folktails", site);
        active = true;
        if (mode == "paper-flow") saveFlow = save;
        if (!water.TryGetColumnFloor(Pond, out int floor) || floor != Pond.z || water.CellIsUnderwater(Pond))
            throw new InvalidDataException("Expected a dry reservoir beside the road");
        foreach (var side in new[] { Vector3Int.left, Vector3Int.right, Vector3Int.up })
            Build("Levee", Pond + side);
        gate = Build("Floodgate", Outlet).GetComponent<Floodgate>();
        gate.SetHeightAndSynchronize(1f);
        sensor = Build("Wildfire.HeatSensor", Outlet + Vector3Int.left * 2).GetComponent<HeatSensor>();
        gate.SetAutomationHeightAndSynchronize(mode == "paper-sill" ? .85f : 0f);
        openAfter = ManualStep(mode);
        if (mode != "paper-closed" && openAfter == 0)
            gate.GetComponent<Automatable>().SetInput(sensor.GetComponent<Automator>());
        liquid.AddCleanWater(Pond, mode switch
        {
            "paper-trickle" => .05f,
            "paper-unit" => .2f,
            "paper-double" => .4f,
            _ => .9f
        });
        Observe(0);
    }

    internal void Reopen()
    {
        active = true;
        sensor = entities.Entities.Select(e => e.GetComponent<HeatSensor>()).Single(s => s);
        gate = entities.Entities.Select(e => e.GetComponent<Floodgate>())
            .Single(g => g && g.GetComponent<BlockObject>().Coordinates == Outlet);
        if (!gate.IsInputOn) throw new InvalidDataException("Lost active gate at reload");
        Observe(0);
    }

    // Sampling on rendered frames can skip an entire fire step at 3×.
    // Defer saving until the dispatch and native consequence pass have ended.
    internal void AfterDispatch()
    {
        if (openAfter > 0 && observed >= openAfter)
        {
            // Use the same height command as a player on the unwired gate.
            // Keep the command outside the fire callback and log the actual step.
            double seconds = Time.realtimeSinceStartupAsDouble - ignitionTime;
            gate.SetHeightAndSynchronize(0f);
            Debug.Log(FormattableString.Invariant($"WAREHOUSE_OPEN after={observed} seconds={seconds:R}"));
            openAfter = 0;
        }
        if (!release) return;
        release = false;
        var checkpoint = saveFlow;
        saveFlow = null;
        checkpoint("flowing");
    }

    internal void Observe(long tick)
    {
        if (!active) return;
        observed = tick;
        if (tick == 1) ignitionTime = Time.realtimeSinceStartupAsDouble;
        if (!gate || !sensor) throw new InvalidDataException("Gate or sensor lost");
        if (saveFlow != null && gate.IsInputOn && water.WaterDepth(Outlet) > 0) release = true;
        Debug.Log(FormattableString.Invariant($"WAREHOUSE_GATE step={tick} heat={sensor.Measurement} threshold={sensor.Threshold} signal={sensor.GetComponent<Automator>().State} wired={gate.IsAutomated} input={gate.IsInputOn} height={gate.Height:R} pond={water.WaterDepth(Pond):R} outlet={water.WaterDepth(Outlet):R} road={water.WaterDepth(Road):R} paper={water.WaterDepth(Paper):R} wet={water.CellIsUnderwater(Paper)}"));
    }
}
