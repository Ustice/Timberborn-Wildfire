using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public readonly record struct AshHarvestTarget(int CellIndex, Vector3 WalkPosition, byte Contamination);

public sealed partial class TimberbornFireRuntime
{
    internal bool TryFindAshHarvestTarget(Vector3Int center, WildfireAshQuality quality,
        AshRouteFailures? failedRoutes, out AshHarvestTarget target)
    {
        target = default;
        if (CurrentGrid() is not { } grid || !TryObserveFireField(out var field)) return false;
        int best = int.MaxValue;
        long revision = FireObservationRevision;
        foreach (var candidate in _ashFieldService.Entries.Values)
        {
            int index = candidate.CellIndex;
            if (candidate.Quality != quality || candidate.Strength <= 0 ||
                failedRoutes?.Deferred(index, revision) == true || (uint)index >= field.TransportFields.Count) continue;
            var (x, y, z) = grid.FromIndex(index);
            if (!TimberbornBoundedCellRange.IsWithinRange(center.x, center.y, center.z, x, y, z, grid,
                    TimberbornGathererPostFertileAshCollectionAdapter.MaxCollectionRangeCells)) continue;
            int distance = TimberbornBoundedCellRange.DistanceSquared(center.x, center.y, center.z, x, y, z);
            if (distance > best || distance == best && index >= target.CellIndex) continue;
            var state = WildfireTransportFieldState.Unpack(field.TransportFields[index]);
            if (state.Ash == 0 || state.Source || (state.AshContamination != 0) != (quality == WildfireAshQuality.Tainted))
                continue;
            if (ProtectedFertilizer(x, y, z, state.AshContamination)) continue;

            best = distance;
            target = new AshHarvestTarget(index, new Vector3(x + .5f, z, y + .5f), state.AshContamination);
        }
        return best != int.MaxValue;
    }

    internal bool IsAshAvailable(int cellIndex, byte contamination)
    {
        if (!TryObserveFireField(out var field) || (uint)cellIndex >= field.TransportFields.Count) return false;
        var state = WildfireTransportFieldState.Unpack(field.TransportFields[cellIndex]);
        if (state.Ash == 0 || state.Source || state.AshContamination != contamination) return false;
        var (x, y, z) = new FireGrid(field.Width, field.Height, field.Depth).FromIndex(cellIndex);
        return !ProtectedFertilizer(x, y, z, contamination);
    }

    // Living crops keep their fertilizer. A tainted deposit poisons the same soil.
    private bool ProtectedFertilizer(int x, int y, int z, byte contamination) =>
        contamination == 0 && TimberbornAshHarvestPlantProtection.IsProtected(_blocks, new Vector3Int(x, y, z));
}
