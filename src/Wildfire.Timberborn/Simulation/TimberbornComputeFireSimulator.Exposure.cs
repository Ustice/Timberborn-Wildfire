using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

public sealed partial class TimberbornComputeFireSimulator
{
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
        var v = CreateRestoredVisualField(cell, air, parameters);
        return new TimberbornVisualFieldValues(v.x, v.y, v.z, v.w).Sample(index, tick, air);
    }
}
