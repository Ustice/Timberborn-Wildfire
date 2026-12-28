using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mapping;

// Water and soil share one ordered input batch. WorkedSoil is the sorted
// index of plots with fertilizer already mixed in, captured before dispatch.
internal readonly record struct EnvironmentInputs(int[] WorkedSoil)
{
    internal List<FireSimChange> Changes { get; } = new();
}

public sealed partial class TimberbornInitialEnvironmentCapture
{
    // Sweep one contiguous slice per dispatch, using the saved clock. A missing
    // surface clears stale pollution after excavation, including on empty cells.
    internal List<FireSimSoilChange>? SoilChanges(FireSimSnapshot field, EnvironmentInputs inputs,
        int seconds = NativeFireClock.DryingSeconds)
    {
        int first = PassiveDrying.FirstCell(field.Tick, seconds);
        int start = (int)((long)first * field.Cells.Length / PassiveDrying.Interval);
        int end = (int)((long)(first + seconds) * field.Cells.Length / PassiveDrying.Interval);
        List<FireSimSoilChange>? changes = null;
        // A large badtide can expose a whole terrace at once. Converted piles
        // drop out on the next sweep, leaving the budget for the next group.
        int remaining = 256;
        int surface = _soil.FirstSurfaceAtOrAbove(start);
        int nextSurface = _soil.CellAtOrEnd(surface, end);
        for (int i = start; i < end; i++)
        {
            byte grade = 0;
            if (i == nextSurface)
            {
                grade = _soil.ContaminationGrade(surface++);
                nextSurface = _soil.CellAtOrEnd(surface, end);
            }
            if (((field.CompanionFields[i] >> 25) & 7u) != grade)
                (changes ??= new()).Add(new(i, grade));

            // Fresh fallout can land on already polluted ground. Submerged
            // piles belong to washout. Revisit pending moves after they settle.
            if (grade == 0 || remaining == 0 || !WildfireTransportFieldState.HasSettledFertileAsh(field.TransportFields[i]))
                continue;
            if (HasLiquidAt(i) || Array.BinarySearch(inputs.WorkedSoil, i) >= 0 || HasPendingAshEdit(field.PendingChanges, i))
                continue;
            inputs.Changes.Add(new(i, SetAshContamination: grade));
            remaining--;
        }
        return changes;
    }

    private static bool HasPendingAshEdit(FireSimChange[] pending, int cell)
    {
        foreach (var edit in pending)
            if (edit.CellIndex == cell && edit.WritesAsh()) return true;
        return false;
    }

    private sealed partial class SoilField
    {
        internal int CellAtOrEnd(int slot, int end) => slot < _cells.Length ? _cells[slot] : end;

        internal byte ContaminationGrade(int slot)
        {
            float level = _values.Contamination(slot);
            return TimberbornTerrainAdapter.QuantizeSoilContamination(level, level > 0);
        }

        internal int FirstSurfaceAtOrAbove(int cell)
        {
            int slot = Array.BinarySearch(_cells, cell);
            return slot < 0 ? ~slot : slot;
        }
    }
}
