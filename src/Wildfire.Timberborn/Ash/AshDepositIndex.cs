using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

// All views describe the same committed deposits. A stationary step can reuse
// them even though each entry's observation tick advances.
internal sealed class AshDepositIndex
{
    private readonly List<FireSimAshWashoutInput> _washout = new();
    private readonly List<TimberbornTaintedAshSoilPoisoningCandidate> _soil = new();
    private readonly List<int> _worked = new();
    private int _fertile, _tainted, _spent, _growth;

    internal AshDepositIndex()
    {
        WashoutCandidates = _washout.AsReadOnly();
        SoilCandidates = _soil.AsReadOnly();
    }

    internal IReadOnlyList<FireSimAshWashoutInput> WashoutCandidates { get; }
    internal IReadOnlyList<TimberbornTaintedAshSoilPoisoningCandidate> SoilCandidates { get; }
    internal int[] WorkedSoil { get; private set; } = Array.Empty<int>();
    internal long EarliestDecayDay { get; private set; } = long.MaxValue;

    internal TimberbornAshFieldSummary Counts { get; private set; }

    internal void Clear()
    {
        BeginRebuild();
        WorkedSoil = Array.Empty<int>();
        Counts = TimberbornAshFieldSummary.Empty;
    }

    internal void BeginRebuild()
    {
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

    internal void FinishRebuild()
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
