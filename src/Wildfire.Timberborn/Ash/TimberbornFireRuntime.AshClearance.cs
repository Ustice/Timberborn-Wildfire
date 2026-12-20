using Timberborn.WaterSystem;
using Timberborn.BlockSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    // Retain actual sites until their first input boundary. Unfinished sites
    // register again on reload, even if the player saved immediately on pause.
    private readonly HashSet<BlockObject> _ashSites = new();

    internal void CheckSiteForAsh(BlockObject block)
    {
        if (block && !block.IsPreview && block.IsUnfinished) _ashSites.Add(block);
    }

    private void ClearSiteAsh(IThreadSafeWaterMap water)
    {
        if (_ashSites.Count == 0) return;
        if (!HasAshDeposits) { _ashSites.Clear(); return; }
        if (_ownedSession is not { } session || _onGround is null || CurrentGrid() is not { } grid) return;

        var footprint = new SortedSet<int>();
        foreach (var site in _ashSites)
        {
            if (!site || site.IsPreview || !site.Positioned) continue;
            foreach (var p in TimberbornEntityComponentCells.OccupiedCoordinates(site))
                if (TimberbornEntityComponentCells.IsInsideGrid(p, grid))
                    footprint.Add(grid.ToIndex(p.x, p.y, p.z));
        }
        if (!footprint.Any(_ashFieldService.Entries.ContainsKey))
        {
            _ashSites.Clear();
            return;
        }
        if (!TryObserveFireField(out var field)) return;
        var trips = _resources.ReadAshTrips();
        var used = new HashSet<int>();
        var moves = new List<LooseAshMove>();
        foreach (int index in footprint)
        {
            if (!_ashFieldService.TryGetEntry(index, out var entry) || entry.LooseStrength <= 0 ||
                !_onGround(index) || water.CellIsUnderwater(Position(index))) continue;
            var cell = WildfireTransportFieldState.Unpack(field.TransportFields[index]);
            if (cell.Ash != entry.Strength || trips.Reserved(index, cell.AshContamination)) continue;
            bool CanCombine(int target) =>
                _ashFieldService.TryGetEntry(target, out var other) && entry.CanStackWith(other) &&
                !trips.Reserved(target, cell.AshContamination);
            var move = LooseAshMove.Plan(grid, field.TransportFields, index, (byte)entry.BoundStrength,
                Available, CanCombine);
            if (move is not { } plan) continue;
            used.Add(plan.Destination);
            moves.Add(plan);
        }
        if (moves.Count > 0 && !session.Simulator.QueueAshMoves(moves)) return;
        _ashSites.Clear();
        foreach (var move in moves) _ashFieldService.RecordMove(move.Source, move.Destination);

        bool Available(int index)
        {
            if (footprint.Contains(index) || used.Contains(index) || !_onGround(index)) return false;
            var tile = Position(index);
            return !_blocks.AnyObjectAt(tile) && !water.CellIsUnderwater(tile);
        }

        Vector3Int Position(int index)
        {
            var (x, y, z) = grid.FromIndex(index);
            return new Vector3Int(x, y, z);
        }
    }
}
