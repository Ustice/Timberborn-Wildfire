using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

// A contiguous envelope in grid layers. Gaps are sampled normally.
internal readonly record struct AshLayers(int First, int Count);

// All views describe the same committed deposits. A stationary step can reuse
// them even though each entry's observation tick advances.
internal sealed class AshDepositIndex
{
    private FireSimStepCoordinator.StationarySequence? _sequence;
    private readonly List<TimberbornAshFieldEntry> _ordered = new();
    private readonly List<FireSimAshWashoutInput> _washout = new();
    private readonly List<TimberbornTaintedAshSoilPoisoningCandidate> _soil = new();
    private readonly List<int> _worked = new();
    private int _fertile, _tainted, _spent, _growth;

    internal AshDepositIndex()
    {
        WashoutCandidates = _washout.AsReadOnly();
        SoilCandidates = _soil.AsReadOnly();
    }

    internal Dictionary<int, TimberbornAshFieldEntry> Entries { get; } = new();
    internal TimberbornAshFieldEntry[] CopyEntries() => _ordered.ToArray();

    internal IReadOnlyList<FireSimAshWashoutInput> WashoutCandidates { get; }
    internal IReadOnlyList<TimberbornTaintedAshSoilPoisoningCandidate> SoilCandidates { get; }
    internal int[] WorkedSoil { get; private set; } = Array.Empty<int>();
    // ReadDeposits visits increasing cell indices. The two ends therefore
    // bound every deposit, including contaminated and actively burning ones.
    internal AshLayers Layers(int area)
    {
        if (_ordered.Count == 0) return default;
        int first = _ordered[0].CellIndex / area;
        return new(first, _ordered[^1].CellIndex / area - first + 1);
    }

    internal long EarliestDecayDay { get; private set; } = long.MaxValue;

    internal TimberbornAshFieldSummary Counts { get; private set; }

    internal void Clear()
    {
        Entries.Clear();
        BeginRebuild();
        WorkedSoil = Array.Empty<int>();
        Counts = TimberbornAshFieldSummary.Empty;
    }

    internal void BeginRebuild()
    {
        _sequence = null;
        _ordered.Clear();
        _worked.Clear();
        _washout.Clear();
        _soil.Clear();
        _fertile = _tainted = _spent = _growth = 0;
        EarliestDecayDay = long.MaxValue;
    }

    // Once per surviving cell, in grid order. Burning deposits can poison
    // soil but cannot wash away until the source goes out.
    internal void Add(TimberbornAshFieldEntry entry)
    {
        _ordered.Add(entry);
        switch (entry.Quality)
        {
            case WildfireAshQuality.Fertile: _fertile++; break;
            case WildfireAshQuality.Tainted: _tainted++; break;
            case WildfireAshQuality.Spent: _spent++; break;
        }
        if (entry.GrantsGrowth) _growth++;
        EarliestDecayDay = Math.Min(EarliestDecayDay, (long)entry.UpdatedDayNumber + entry.DecayInterval);
        if (entry.BoundStrength > 0) _worked.Add(entry.CellIndex);
        if (entry.SoilCandidate is { } source) _soil.Add(source);
        if (!entry.IsActiveSource && entry.Strength > 0)
            _washout.Add(new(entry.CellIndex, TimberbornAshFieldService.StrengthToAshUnits(entry.Strength)));
    }

    // Keep the live lookup intact while the service reads prior deposit ages.
    internal void FinishRebuild(FireSimStepCoordinator.StationarySequence? sequence)
    {
        Entries.Clear();
        foreach (var entry in _ordered) Entries.Add(entry.CellIndex, entry);
        FinishViews();
        _sequence = sequence;
    }

    internal void Restore(TimberbornAshFieldSnapshot snapshot, uint tick, int dayNumber)
    {
        Clear();
        foreach (var entry in snapshot.Entries)
        {
            if (entry.PersistenceVersion is <= 0 or > TimberbornAshFieldEntry.CurrentPersistenceVersion ||
                entry.CellIndex < 0 || entry.Quality == WildfireAshQuality.None || entry.Strength <= 0) continue;
            Entries[entry.CellIndex] = entry with
            {
                Strength = Math.Clamp(entry.Strength, 1, TimberbornAshFieldService.MaxStrength),
                UpdatedTick = tick,
                UpdatedDayNumber = entry.UpdatedDayNumber == 0 ? dayNumber : entry.UpdatedDayNumber,
            };
        }
        // Snapshot rows can arrive unordered and the last valid duplicate wins.
        foreach (var entry in Entries.Values.OrderBy(entry => entry.CellIndex))
            Add(entry);
        FinishViews();
    }

    // A stationary step changes only the observation tick. Keep both the
    // live lookup and the rows used by saves current without reinserting cells.
    internal bool TryAdvance(uint tick, FireSimStepCoordinator.StationarySequence? sequence)
    {
        if (sequence is null || !sequence.SharesTransportWith(_sequence)) return false;
        for (int i = 0; i < _ordered.Count; i++)
        {
            var entry = _ordered[i] with { UpdatedTick = tick };
            _ordered[i] = entry;
            Entries[entry.CellIndex] = entry;
        }
        _sequence = sequence;
        return true;
    }

    private void FinishViews()
    {
        Counts = TimberbornAshFieldSummary.Empty with
        {
            FertileAshCellCount = _fertile,
            SpentAshCellCount = _spent,
            TaintedAshCellCount = _tainted,
            GrowthCandidateCellCount = _growth,
            GrowthSkippedTaintedCellCount = _tainted
        };

        // Cleanup and rendering use array identity to skip unchanged plots.
        if (PlotsChanged()) WorkedSoil = _worked.ToArray();
    }

    private bool PlotsChanged()
    {
        if (_worked.Count != WorkedSoil.Length) return true;
        for (int i = 0; i < _worked.Count; i++)
            if (_worked[i] != WorkedSoil[i]) return true;
        return false;
    }
}
