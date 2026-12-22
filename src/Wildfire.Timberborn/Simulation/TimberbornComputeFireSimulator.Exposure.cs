using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

public sealed partial class TimberbornComputeFireSimulator
{
    // Copy out IDs only. Never touch native needs while borrowing the field.
    internal void FindFlameContacts(uint tick, IReadOnlyList<TimberbornBeaverPositionSample> residents, List<Guid> contacts)
    {
        if (!_step.TryBorrowSettledField(this, tick, out var cells, out _)) return;
        for (int i = 0; i < residents.Count; i++)
        {
            var resident = residents[i];
            if (FlameExposure.Touching(Grid, cells, resident.X, resident.Y, resident.Z))
                contacts.Add(Guid.Parse(resident.BeaverId));
        }
    }

    // Reuse the save restoration projection for just the occupied neighborhoods.
    // No simulator calls or observer callbacks while borrowing these planes.
    internal bool TrySampleSettledCells(FireGrid grid, uint tick, HashSet<int> indices,
        Dictionary<int, TimberbornGpuVisualFieldSample> samples)
    {
        if (grid != Grid || !_step.TryBorrowSettledField(this, tick, out var cells, out var transport))
            return false;

        foreach (int index in indices)
            samples.Add(index, ProjectSample(index, tick, cells[index], transport[index], _parameters));
        return true;
    }

    internal static TimberbornGpuVisualFieldSample ProjectSample(int index, uint tick, ushort cell,
        uint transport, FireSimParameters parameters)
    {
        var air = WildfireTransportFieldState.Unpack(transport);
        var v = TimberbornVisualFieldProjection.Project(cell, air, parameters);
        return new TimberbornVisualFieldValues(v.x, v.y, v.z, v.w).Sample(index, tick, air);
    }
}
