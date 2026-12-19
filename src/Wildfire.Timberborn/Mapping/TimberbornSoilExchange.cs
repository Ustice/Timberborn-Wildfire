using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mapping;

public sealed partial class TimberbornInitialEnvironmentCapture
{
    // Sweep one contiguous slice per dispatch, using the saved clock. A missing
    // surface clears stale pollution after excavation, including on empty cells.
    internal List<FireSimSoilChange>? SoilChanges(FireSimSnapshot field, int seconds = NativeFireClock.DryingSeconds)
    {
        int first = PassiveDrying.FirstCell(field.Tick, seconds);
        int start = (int)((long)first * field.Cells.Length / PassiveDrying.Interval);
        int end = (int)((long)(first + seconds) * field.Cells.Length / PassiveDrying.Interval);
        List<FireSimSoilChange>? changes = null;
        int surface = _soil.FirstSurfaceAtOrAbove(start);
        for (int i = start; i < end; i++)
        {
            byte grade = 0;
            if (surface < _soil.Count && _soil.CellAt(surface) == i)
            {
                var sample = _soil[surface++];
                grade = TimberbornTerrainAdapter.QuantizeSoilContamination(sample.Contamination, sample.IsContaminated);
            }
            if (((field.CompanionFields[i] >> 25) & 7u) != grade)
                (changes ??= new()).Add(new(i, grade));
        }
        return changes;
    }

    private sealed partial class SoilField
    {
        internal int CellAt(int index) => _cells[index];
        internal int FirstSurfaceAtOrAbove(int cell)
        {
            int slot = Array.BinarySearch(_cells, cell);
            return slot < 0 ? ~slot : slot;
        }
    }
}
