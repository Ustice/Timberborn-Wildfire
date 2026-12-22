using Timberborn.Common;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

// A geometric survey can point out deposits. Only a worker can prove a route,
// reserve storage and request a receipt for an actual pickup.
internal readonly record struct NearbyAsh(int Index, int DistanceSquared, byte Strength, byte Contamination)
{
    internal NearbyAsh Loose(TimberbornAshFieldEntry entry) =>
        this with { Strength = (byte)Math.Max(0, Strength - entry.BoundStrength) };

    internal bool NearerThan(NearbyAsh? other) => other is not { } p ||
        DistanceSquared < p.DistanceSquared || DistanceSquared == p.DistanceSquared && Index < p.Index;
}

internal readonly record struct AshGatheringArea(FireGrid Grid, int X, int Y, int Z, IReadOnlyList<uint> Transport)
{
    internal static int? IndexOf(FireGrid grid, Vector3Int tile) =>
        (uint)tile.x < grid.Width && (uint)tile.y < grid.Height && (uint)tile.z < grid.Depth
            ? grid.ToIndex(tile.x, tile.y, tile.z) : null;

    // A selected pile stays visible while fallout changes its grade.
    // Both worker search paths must still wait for the source to settle.
    internal NearbyAsh? AtCenter(TimberbornAshFieldEntry entry) =>
        ReadCurrent(entry, requireSettled: false) is { DistanceSquared: 0 } deposit && deposit.Loose(entry) is { Strength: > 0 } loose
            ? loose : null;

    // Membership follows Timberborn's terrain outline. Distance only
    // orders deposits already inside it. The inspector checks one tile.
    internal NearbyAsh? Read(TimberbornAshFieldEntry entry, ReadOnlyHashSet<Vector3Int> tiles)
    {
        if ((uint)entry.CellIndex >= Grid.CellCount) return null;
        var (x, y, z) = Grid.FromIndex(entry.CellIndex);
        return tiles.Contains(new Vector3Int(x, y, z)) ? ReadCurrent(entry, requireSettled: true) : null;
    }

    // A flag in a burned forest should only probe its own outline. On a
    // nearly clean map it's cheaper to check the few deposits instead.
    // Keep both enumerators unboxed and scoped to one survey or job search.
    internal struct Search
    {
        private readonly AshGatheringArea _area;
        private readonly ReadOnlyHashSet<Vector3Int> _tiles;
        private readonly AshCandidates _candidates;
        private readonly Dictionary<int, TimberbornAshFieldEntry>? _lookup;
        private HashSet<Vector3Int>.Enumerator _positions;
        private Dictionary<int, TimberbornAshFieldEntry>.ValueCollection.Enumerator _entries;

        internal Search(AshGatheringArea area, ReadOnlyHashSet<Vector3Int> tiles,
            Dictionary<int, TimberbornAshFieldEntry> entries, AshCandidates candidates) : this()
        {
            _area = area;
            _tiles = tiles;
            _candidates = candidates;
            if (entries.Count == 0 || entries.Count < tiles.Count)
                _entries = entries.Values.GetEnumerator();
            else
            {
                _lookup = entries;
                _positions = tiles.GetEnumerator();
            }
        }

        internal bool TryNext(out TimberbornAshFieldEntry entry, out NearbyAsh deposit)
        {
            if (_lookup is null)
            {
                while (_entries.MoveNext())
                {
                    entry = _entries.Current;
                    if (!_candidates.Accepts(entry.Quality) || _area.Read(entry, _tiles) is not { } found) continue;
                    deposit = found;
                    return true;
                }
            }
            else
            {
                while (_positions.MoveNext())
                {
                    if (IndexOf(_area.Grid, _positions.Current) is not { } index || !_lookup.TryGetValue(index, out entry) ||
                        !_candidates.Accepts(entry.Quality) || _area.ReadCurrent(entry, requireSettled: true) is not { } found) continue;
                    deposit = found;
                    return true;
                }
            }
            entry = default;
            deposit = default;
            return false;
        }
    }

    private NearbyAsh? ReadCurrent(TimberbornAshFieldEntry entry, bool requireSettled)
    {
        int index = entry.CellIndex;
        if (entry.Strength <= 0 || entry.Quality is not (WildfireAshQuality.Fertile or WildfireAshQuality.Tainted) ||
            (uint)index >= Grid.CellCount || (uint)index >= Transport.Count) return null;
        var (x, y, z) = Grid.FromIndex(index);

        // A washout or change of grade takes precedence over the sparse index.
        var state = WildfireTransportFieldState.Unpack(Transport[index]);
        if (state.Ash is 0 or > TimberbornAshFieldService.MaxStrength || (requireSettled && state.Source) ||
            (state.AshContamination != 0) != (entry.Quality == WildfireAshQuality.Tainted)) return null;
        return new(index, TimberbornBoundedCellRange.DistanceSquared(X, Y, Z, x, y, z),
            state.Ash, state.AshContamination);
    }
}

internal record struct AshSurvey
{
    private readonly NearbyAsh? _previous;
    internal AshSurvey(NearbyAsh? previous) : this() => _previous = previous;

    internal int Fertile { get; private set; }
    internal int Tainted { get; private set; }
    internal int Protected { get; private set; }
    internal bool Located { get; private set; }
    internal NearbyAsh? NearestFertile { get; private set; }
    internal NearbyAsh? NearestTainted { get; private set; }

    private NearbyAsh? _following;

    internal bool MoreFertile => _previous is { Contamination: 0 } && Fertile > NearestFertile?.Strength;
    internal bool MoreTainted => _previous is { Contamination: > 0 } && Tainted > NearestTainted?.Strength;

    internal NearbyAsh? Locate(WildfireAshQuality grade)
    {
        if (grade is not (WildfireAshQuality.Fertile or WildfireAshQuality.Tainted)) return null;
        bool tainted = grade == WildfireAshQuality.Tainted;
        if (_following is { } next && (next.Contamination > 0) == tainted) return next;
        return tainted ? NearestTainted : NearestFertile;
    }

    internal void Include(NearbyAsh deposit, bool livingPlant, TimberbornAshFieldEntry entry = default)
    {
        if (livingPlant && deposit.Contamination == 0)
        {
            Protected += deposit.Strength;
            return;
        }

        var loose = deposit.Loose(entry);
        Protected += deposit.Strength - loose.Strength;
        if (loose.Strength == 0) return;
        deposit = loose;

        // Find the next site in distance and cell order while counting.
        // The previous site can disappear between clicks. No list survives.
        if (_previous is { } prior && (prior.Contamination > 0) == (deposit.Contamination > 0))
        {
            if (prior.Index == deposit.Index) Located = true;
            if (prior.NearerThan(deposit) && deposit.NearerThan(_following)) _following = deposit;
        }

        if (deposit.Contamination > 0)
        {
            Tainted += deposit.Strength;
            if (deposit.NearerThan(NearestTainted)) NearestTainted = deposit;
        }
        else
        {
            Fertile += deposit.Strength;
            if (deposit.NearerThan(NearestFertile)) NearestFertile = deposit;
        }
    }
}

// Scratch for one job search. This counts planned pickups only. It never owns
// ash, and a worker still needs physical arrival and a simulator receipt.
internal sealed class AshTripSurvey
{
    private readonly Dictionary<(int Cell, byte Band), int> _incoming = new();

    internal void Clear() => _incoming.Clear();

    internal void Include(int cell, AshHarvestCycle trip)
    {
        if (trip.Phase is not (AshHarvestPhase.Approaching or AshHarvestPhase.Harvesting or AshHarvestPhase.ReadyToCollect))
            return;
        var key = (cell, trip.Contamination);
        _incoming.TryGetValue(key, out int count);
        _incoming[key] = count + 1;
    }

    internal bool Reserved(int cell, byte band) => _incoming.ContainsKey((cell, band));

    internal bool Covered(NearbyAsh site) =>
        _incoming.TryGetValue((site.Index, site.Contamination), out int count) && count >= site.Strength;
}
