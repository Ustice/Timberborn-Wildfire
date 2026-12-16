using System;
using System.IO;
using System.Linq;
using Timberborn.Automation;
using Wildfire.Timberborn.Automation;
using Timberborn.BlockSystem;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.WaterBuildings;
using Timberborn.WaterSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// A dry 1x1 reservoir immediately east of a vanilla floodgate. All water
// enters before the order is confirmed. No direct water changes during play.
public sealed class GroveFloodgate(ConstructionFactory construction, TemplateNameMapper templates,
    BlockValidator validator, IThreadSafeWaterMap water, IWaterService liquid, EntityRegistry entities,
    EntitySelectionService selection, FireConditionFragment condition)
{
    private readonly string choice = File.Exists(PathAt("gate")) ? File.ReadAllText(PathAt("gate")) : "";
    private static string PathAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private static readonly Vector3Int Tree = new(23, 10, 4);
    private static readonly Vector3Int Outlet = Tree + Vector3Int.right;
    private static readonly Vector3Int Pond = Outlet + Vector3Int.right;
    private Floodgate gate;
    private HeatSensor sensor;
    private GroveAirCircuit air;
    public bool HasAir => choice.StartsWith("air-", StringComparison.Ordinal);
    public bool HasSensor => choice is "sensor" or "unwired" or "sensor-sill";
    private readonly bool inspect = File.Exists(PathAt("inspect"));
    public bool Continuing { get; } = File.Exists(PathAt("continue"));
    public int Duration => !Continuing ? 120 : choice switch
    {
        "sensor" or "sensor-sill" => 27, "late" => 75, "air-high" => 80, _ => 288
    };

    public bool CaptureContinuation(long step) => Continuing && step > 0 && step < Duration &&
        choice switch
        {
            "sensor" or "sensor-sill" => step is 2 or 3 or 5 or 13,
            "air-high" => step is 3 or 6 or 11 or 21 or 41 or 54 or 76,
            _ => step % 24 == 0 || step is 13 or 14 or 35
        };
    public bool Active => choice.Length != 0;

    public void Prepare(bool resumed)
    {
        if (resumed)
            gate = entities.Entities.Select(e => e.GetComponent<Floodgate>()).Single(g => g &&
                g.GetComponent<BlockObject>().Coordinates == Outlet);
        else
        {
            if (!water.TryGetColumnFloor(Pond, out int floor) || floor != Pond.z || water.CellIsUnderwater(Pond))
                throw new InvalidDataException("Expected a dry, level pond site.");
            foreach (var side in new[] {Vector3Int.up, Vector3Int.down, Vector3Int.right})
                Build("Levee", Pond + side);
            gate = Build("Floodgate", Outlet).GetComponent<Floodgate>();
            gate.SetHeightAndSynchronize(1f);
            liquid.AddCleanWater(Pond, .9f);
        }
        if (HasSensor)
        {
            sensor = resumed ? entities.Entities.Select(e => e.GetComponent<HeatSensor>()).Single(s => s)
                : Build("Wildfire.HeatSensor", Tree + Vector3Int.down * 2).GetComponent<HeatSensor>();
            if (!resumed)
            {
                // Exercise the player default. Configuring a threshold here could hide an ineffective new sensor.
                gate.SetAutomationHeightAndSynchronize(choice == "sensor-sill" ? .85f : 0f);
                if (choice != "unwired") gate.GetComponent<Automatable>().SetInput(sensor.GetComponent<Automator>());
            }
        }
        if (HasAir) air = new GroveAirCircuit(this, gate, entities, resumed, choice);
        Debug.Log($"BURN gate setup={choice} resumed={resumed} height={gate.Height}");
    }

    internal BlockObject Build(string name, Vector3Int position, Orientation orientation = Orientation.Cw0)
    {
        var blueprint = templates.GetTemplate(name + ".Folktails").Blueprint;
        var placement = new Placement(position, orientation, default);
        if (!validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), placement))
            throw new InvalidDataException($"Cannot place {name} at {position}");
        return construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
    }

    private void Inspect(long step)
    {
        if (step is 0 or 30 or 82)
            selection.Select(entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b => b && b.Coordinates == Tree));
        if (step is 49 or 94) selection.Select(gate);
        if (step is 68 or 108) selection.Unselect();
        if (step is 4 or 10 or 37 or 45 or 53 or 58 or 88 or 101)
        {
            var panel = (VisualElement)typeof(FireConditionFragment)
                .GetField("_panel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .GetValue(condition);
            string text = string.Join(" | ", panel.Query<Label>().ToList().Select(l => l.text));
            Debug.Log($"BURN reading={step} on={panel.panel != null && panel.resolvedStyle.display != DisplayStyle.None} text={text}");
            if (step is 37 or 88 or 101) ScreenCapture.CaptureScreenshot(PathAt($"inspect-{step}.png"));
        }
    }

    public void Observe(long step)
    {
        if (Continuing && !HasSensor && !HasAir)
        {
            if (step == 0) selection.Select(entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b => b && b.Coordinates == Tree));
            return;
        }
        if (inspect) Inspect(step);
        if (HasAir) air.Observe(step, selection);
        else if (HasSensor)
        {
            if (step == 0 || step == 40) selection.Select(sensor);
            if (step == 13) selection.Select(gate);
            if (step == 60) selection.Unselect();
            Debug.Log($"BURN sensor={step} heat={sensor.Measurement} mode={sensor.Mode} threshold={sensor.Threshold} signal={sensor.GetComponent<Automator>().State} wired={gate.IsAutomated} input={gate.IsInputOn}");
        }
        else if (step == (choice == "late" ? 25 : 5) && choice != "closed")
            gate.SetHeightAndSynchronize(choice == "half" ? .5f : 0f);
        if (step == 6 && choice == "pulse") gate.SetHeightAndSynchronize(1f);
        Debug.Log(FormattableString.Invariant($"BURN gate={step} height={gate.Height:R} pond={water.WaterDepth(Pond):R} outlet={water.WaterDepth(Outlet):R} tree={water.WaterDepth(Tree):R} wet={water.CellIsUnderwater(Tree)}"));
    }
}
