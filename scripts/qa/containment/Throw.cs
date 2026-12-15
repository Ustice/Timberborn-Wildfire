using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Fixed cell for a recorded application, or the footing of a hypothetical
// loaded volunteer. No movement, pathfinding, new intake or time credit.
internal readonly struct Throw
{
    private readonly int cell;
    private readonly int? bell;

    internal Throw(string plan)
    {
        const string prefix = "path@";
        if (plan.StartsWith(prefix, StringComparison.Ordinal))
        {
            var indices = plan.Substring(prefix.Length).Split(',');
            cell = int.Parse(indices[0]);
            bell = int.Parse(indices[1]);
        }
        else
        {
            cell = int.Parse(plan);
            bell = null;
        }
    }

    internal int Target(TimberbornComputeFireSimulator sim, IReadOnlyList<ushort> cells)
    {
        if (bell is not int station)
            return PackedCell.BurningLevel(cells[cell]) > 0 && PackedCell.Fuel(cells[cell]) > 0 ? cell : -1;

        var grid = sim.Grid;
        var (x, y, z) = grid.FromIndex(cell);
        var air = sim.ReadTransportFields();
        var hazards = new WalkHazards(grid, cells, air);
        if (hazards.Risk(new WalkPoint(x + .5, y + .5, z)) is < 0 or >= 2) return -1;
        var field = new FireFieldObservation(grid.Width, grid.Height, grid.Depth, cells, air);
        var position = new Vector3(x + .5f, z, y + .5f);
        // Use the bell tile as the range origin. Its whole approach is well inside coverage.
        var point = grid.FromIndex(station);
        var center = new Vector3(point.X + .5f, point.Z, point.Y + .5f);
        return WardenTargetSelector.ClosestFlame(field, center, FireBellStation.ResponseRange, position, position);
    }
}
