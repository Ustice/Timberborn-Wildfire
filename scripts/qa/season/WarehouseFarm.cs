using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.SelectionSystem;
using Timberborn.StatusSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Tools;

namespace Wildfire.Research;

// After inspecting the repaired shaft, mark one existing crop using the player tool.
// Leave the gathering flags, farm priorities, labor and field untouched.
public sealed class WarehouseFarm(EntityRegistry entities, EntitySelectionService selection, CameraService camera,
    TimberbornFertilizeTool tool, TimberbornFertilizeDesignationService orders, FireSafetyField field,
    WorkingHoursManager hours)
{
    private static readonly Vector3Int Position = new(81, 52, 5);
    private static readonly int Cell = Position.x + 128 * (Position.y + 128 * Position.z);
    private FertilizerSatchel[] satchels;
    private Flag[] flags;
    private bool carried;
    private bool finished;
    internal bool Started => satchels != null;

    // Observe the actual warning through the withdrawal, refill and end of shift.
    // Log transitions only. The farm and both flags keep their usual priorities.
    private sealed class Flag(BlockObject block)
    {
        private readonly FertileAshOutput output = block.GetComponent<FertileAshOutput>();
        private readonly StatusToggle warning = AshWatch.NoWorkWarning(block);
        private (int Stock, bool Work, bool Warning)? last;

        public void Observe(bool work)
        {
            int stock = output.Inventory.TotalAmountInStock;
            var state = (stock, work, warning.IsActive);
            if (last == state) return;
            last = state;
            Debug.Log($"FARM_FLAG x={block.Coordinates.x} stock={stock} work={work} warning={warning.IsActive}");
        }
    }

    internal void Start(string mode, Action<string> checkpoint, SpeedManager speed)
    {
        var plant = entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b => b && b.Positioned &&
            !b.IsPreview && b.Coordinates == Position && b.GetComponent<TemplateSpec>().TemplateName == "Carrot");
        if (!plant.GetComponent<Growable>().GrowthInProgress) throw new InvalidDataException("Expected a growing carrot");
        satchels = entities.Entities.Select(e => e.GetComponent<FertilizerSatchel>()).Where(s => s).ToArray();
        flags = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.Positioned && !b.IsPreview && b.IsFinished &&
                b.Coordinates.y == 68 && b.Coordinates.z == 5 && b.Coordinates.x is 68 or 69 &&
                b.GetComponent<TemplateSpec>().TemplateName == "GathererFlag.Folktails")
            .Select(b => new Flag(b)).ToArray();
        if (flags.Length != 2) throw new InvalidDataException("Missing field gatherers");
        carried = mode == "carrot-resume";
        finished = mode == "carrot-control";
        if (orders.FertilizeDesignationCount != (carried ? 1 : 0) || satchels.Count(s => s.Loaded) != (carried ? 1 : 0))
            throw new InvalidDataException("Unexpected stock in transit or pending order");
        camera.RestoreState(new CameraState(new Vector3(Position.x + .5f, Position.z, Position.y + .5f), .4f, 7, 59));
        selection.Select(plant);
        if (!carried && !finished)
        {
            var apply = typeof(TimberbornFertilizeTool).GetMethod("ApplyDesignations", BindingFlags.NonPublic | BindingFlags.Instance)
                ?? throw new MissingMethodException("Fertilizer tool action");
            apply.Invoke(tool, new object[] { new[] { Position }, false });
        }
        if (orders.HasFertilizeDesignation(Cell) == finished) throw new InvalidDataException("Wrong carrot order");
        if (!carried) checkpoint("plot");
        speed.ChangeSpeed(3);
    }

    internal void Sample(Action<string> checkpoint, SpeedManager speed)
    {
        foreach (var flag in flags) flag.Observe(hours.AreWorkingHours);
        if (finished) return;
        if (!carried && satchels.Any(s => s && s.Loaded))
        {
            carried = true;
            checkpoint("satchel");
            speed.ChangeSpeed(3);
        }
        if (!orders.HasFertilizeDesignation(Cell)) throw new InvalidDataException("Lost carrot mark");
        if ((IncidentWatch.ReadField(field).TransportFields[Cell] >> 9 & 63) != 1) return;
        if (!carried) throw new InvalidDataException("Lost order before pickup");
        finished = true;
        checkpoint("applied");
        speed.ChangeSpeed(3);
    }
}
