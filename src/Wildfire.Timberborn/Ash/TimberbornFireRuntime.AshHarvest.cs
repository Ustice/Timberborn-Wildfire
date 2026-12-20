using Timberborn.Common;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public readonly record struct AshHarvestTarget(int CellIndex, Vector3 WalkPosition, byte Contamination);

public sealed partial class TimberbornFireRuntime
{
    private AshGatheringArea? GatheringArea(Vector3Int center)
    {
        if (CurrentGrid() is not { } grid || !TryObserveFireField(out var field)) return null;
        return new(grid, center.x, center.y, center.z, field.TransportFields);
    }

    // Hover runs every input frame. Only a click or an open panel needs
    // to validate the sparse index against the current transport field.
    internal bool HasLooseAsh(Vector3Int tile) =>
        InitializedGrid is { } grid && _ashFieldService.HasLooseAsh(grid, tile);

    internal AshDepositReading? LooseAshAt(Vector3Int tile)
    {
        if (!IsWildfireEnabled() || GatheringArea(tile) is not { } area ||
            AshGatheringArea.IndexOf(area.Grid, tile) is not { } index) return null;
        if (!_ashFieldService.TryGetEntry(index, out var entry) || area.AtCenter(entry) is not { } loose)
            return null;
        return new(loose.Strength, loose.Contamination > 0, entry.UpdatedDayNumber, entry.DecayInterval);
    }

    internal AshSurvey? SurveyAsh(Vector3Int center, ReadOnlyHashSet<Vector3Int> tiles, NearbyAsh? previous)
    {
        if (!IsWildfireEnabled() || GatheringArea(center) is not { } area) return null;
        var survey = new AshSurvey(previous);
        var search = _ashFieldService.Search(area, tiles, new(WildfireAshQuality.None, true, true));
        while (search.TryNext(out var entry, out var deposit))
        {
            var (x, y, z) = area.Grid.FromIndex(deposit.Index);
            survey.Include(deposit, ProtectedFertilizer(x, y, z, deposit.Contamination), entry);
        }
        return survey;
    }

    internal bool HasAshDeposits => _ashFieldService.Entries.Count != 0;

    internal bool TryFindAshHarvestTarget(Vector3Int center, ReadOnlyHashSet<Vector3Int> tiles, AshCandidates candidates,
        AshRouteFailures failedRoutes, out AshHarvestTarget target)
    {
        target = default;
        if (GatheringArea(center) is not { } area) return false;
        failedRoutes.SearchFrom(center.x, center.y, center.z, candidates.Priority);
        NearbyAsh? best = null;
        AshTripSurvey? trips = null;
        long revision = FireObservationRevision;
        var search = _ashFieldService.Search(area, tiles, candidates);
        while (search.TryNext(out var candidate, out var deposit))
        {
            deposit = deposit.Loose(candidate);
            if (deposit.Strength == 0) continue;
            if (!failedRoutes.Prefer(deposit, best, revision)) continue;
            var (x, y, z) = area.Grid.FromIndex(deposit.Index);
            if (ProtectedFertilizer(x, y, z, deposit.Contamination)) continue;
            trips ??= _resources.ReadAshTrips();
            if (trips.Covered(deposit)) continue;
            best = deposit;
            target = new AshHarvestTarget(deposit.Index, new Vector3(x + .5f, z, y + .5f), deposit.Contamination);
        }
        return best.HasValue;
    }

    internal bool IsAshAvailable(int cellIndex, byte contamination)
    {
        if (!TryObserveFireField(out var field) || (uint)cellIndex >= field.TransportFields.Count) return false;
        var state = WildfireTransportFieldState.Unpack(field.TransportFields[cellIndex]);
        if (state.Ash is 0 or > TimberbornAshFieldService.MaxStrength || state.Source || state.AshContamination != contamination) return false;
        var (x, y, z) = new FireGrid(field.Width, field.Height, field.Depth).FromIndex(cellIndex);
        if (contamination == 0 && _ashFieldService.TryGetEntry(cellIndex, out var entry) &&
            state.Ash <= entry.BoundStrength) return false;
        return !ProtectedFertilizer(x, y, z, contamination);
    }

    // Living crops keep their fertilizer. A tainted deposit poisons the same soil.
    private bool ProtectedFertilizer(int x, int y, int z, byte contamination) =>
        contamination == 0 && TimberbornAshHarvestPlantProtection.IsProtected(_blocks, new Vector3Int(x, y, z));
}
