using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Fixed cell for a recorded application, or the footing of a hypothetical
// loaded volunteer. No movement, pathfinding, new intake or time credit.
internal readonly struct Throw
{
    private readonly int cell;
    private readonly bool fromPath;

    internal Throw(string plan)
    {
        const string prefix = "path@";
        fromPath = plan.StartsWith(prefix, StringComparison.Ordinal);
        cell = int.Parse(fromPath ? plan.Substring(prefix.Length) : plan);
    }

    internal int Target(TimberbornComputeFireSimulator sim, IReadOnlyList<ushort> cells)
    {
        if (!fromPath)
            return PackedCell.BurningLevel(cells[cell]) > 0 && PackedCell.Fuel(cells[cell]) > 0 ? cell : -1;

        var grid = sim.Grid;
        var (x, y, z) = grid.FromIndex(cell);
        var air = sim.ReadTransportFields();
        var hazards = new WalkHazards(grid, cells, air);
        if (hazards.Risk(new WalkPoint(x + .5, y + .5, z)) is < 0 or >= 2) return -1;
        var field = new FireFieldObservation(grid.Width, grid.Height, grid.Depth, cells, air);
        var position = new Vector3(x + .5f, z, y + .5f);
        // At the crossing the entire throw volume is inside the bell radius.
        // Scan in cell order to break equal-distance ties as the player build does.
        float nearest = float.PositiveInfinity;
        int target = -1;
        for (int i = 0; i < cells.Count; i++)
        {
            if (!field.CanSuppress(i)) continue;
            var point = grid.FromIndex(i);
            var center = new Vector3(point.X + .5f, point.Z, point.Y + .5f);
            float distance = (center - position).sqrMagnitude;
            if (distance >= nearest || !WardenTargetSelector.InReach(center, position)) continue;
            nearest = distance;
            target = i;
        }
        return target;
    }
}
