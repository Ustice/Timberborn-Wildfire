using Wildfire.Core;
using Candidate = Wildfire.Timberborn.Ash.TimberbornFertileAshCollectionCandidate;

namespace Wildfire.Timberborn.Ash;

public readonly record struct TimberbornFertileAshCollectionAdapterResult(
    int GathererPostCount,
    int CandidateCellCount,
    int ReachableCellCount,
    int CollectedGoodCount,
    IReadOnlyList<TimberbornFertileAshCollectedCell> CollectedCells);

public readonly record struct TimberbornFertileAshCollectionSummary(
    int GathererPostCount,
    int CandidateCellCount,
    int ReachableCellCount,
    int CollectedGoodCount,
    int DepletedAshCellCount,
    int SkippedTaintedOrSpentCellCount)
{
    public static readonly TimberbornFertileAshCollectionSummary Empty = new(
        GathererPostCount: 0,
        CandidateCellCount: 0,
        ReachableCellCount: 0,
        CollectedGoodCount: 0,
        DepletedAshCellCount: 0,
        SkippedTaintedOrSpentCellCount: 0);

    public string ToLogToken(uint tick)
    {
        return "wildfire_timberborn_fertile_ash_collection_applied " +
            $"tick={tick} " +
            $"gatherer_posts={GathererPostCount} " +
            $"candidate_cells={CandidateCellCount} " +
            $"reachable_cells={ReachableCellCount} " +
            $"collected_goods={CollectedGoodCount} " +
            $"depleted_ash_cells={DepletedAshCellCount} " +
            $"skipped_tainted_or_spent_cells={SkippedTaintedOrSpentCellCount}";
    }
}

public interface ITimberbornFertileAshCollectionAdapter
{
    TimberbornFertileAshCollectionAdapterResult Collect(
        uint tick,
        IReadOnlyList<TimberbornFertileAshCollectionCandidate> candidates);
}

public sealed class UnavailableTimberbornFertileAshCollectionAdapter : ITimberbornFertileAshCollectionAdapter
{
    public static readonly UnavailableTimberbornFertileAshCollectionAdapter Instance = new();

    private UnavailableTimberbornFertileAshCollectionAdapter()
    {
    }

    public TimberbornFertileAshCollectionAdapterResult Collect(
        uint tick,
        IReadOnlyList<TimberbornFertileAshCollectionCandidate> candidates)
    {
        if (candidates is null)
        {
            throw new ArgumentNullException(nameof(candidates));
        }

        throw new InvalidOperationException("Fertile ash collection adapter is unavailable.");
    }
}

internal static class FertileAshCandidates
{
    internal static (IReadOnlyList<Candidate> Cells, int Skipped) Select(
        IReadOnlyDictionary<int, TimberbornAshFieldEntry> entries)
    {
        List<Candidate>? cells = null;
        int skipped = 0;
        foreach (var entry in entries.Values)
        {
            if (entry.Quality is WildfireAshQuality.Spent or WildfireAshQuality.Tainted) skipped++;
            if (entry.Quality != WildfireAshQuality.Fertile || entry.IsActiveSource) continue;
            int loose = entry.LooseStrength;
            if (loose <= 0) continue;

            cells ??= new();
            cells.Add(new(entry.CellIndex, loose));
        }

        return (cells is null ? Array.Empty<Candidate>() : cells, skipped);
    }
}

public sealed class TimberbornFertileAshCollectionService
{
    public const int StrengthPerGood = 1;

    private readonly ITimberbornFertileAshCollectionAdapter _adapter;
    private readonly ITimberbornFireLogSink _logSink;

    public TimberbornFertileAshCollectionService(
        ITimberbornFertileAshCollectionAdapter? adapter = null,
        ITimberbornFireLogSink? logSink = null)
    {
        _adapter = adapter ?? UnavailableTimberbornFertileAshCollectionAdapter.Instance;
        _logSink = logSink ?? NullTimberbornFireLogSink.Instance;
    }

    public TimberbornFertileAshCollectionSummary LastSummary { get; private set; } =
        TimberbornFertileAshCollectionSummary.Empty;

    public TimberbornFertileAshCollectionSummary Apply(
        uint tick,
        TimberbornAshFieldService ashFieldService,
        Action<TimberbornFertileAshCollectedCell>? onCollectedCell = null)
    {
        if (ashFieldService is null)
        {
            throw new ArgumentNullException(nameof(ashFieldService));
        }

        var (candidates, skippedTaintedOrSpent) = FertileAshCandidates.Select(ashFieldService.Entries);
        TimberbornFertileAshCollectionAdapterResult adapterResult = candidates.Count == 0
            ? new TimberbornFertileAshCollectionAdapterResult(
                GathererPostCount: 0,
                CandidateCellCount: 0,
                ReachableCellCount: 0,
                CollectedGoodCount: 0,
                CollectedCells: Array.Empty<TimberbornFertileAshCollectedCell>())
            : _adapter.Collect(tick, candidates);

        int depleted = 0;
        foreach (var cell in adapterResult.CollectedCells)
        {
            onCollectedCell?.Invoke(cell);
            var removal = ashFieldService.CalculateCollectedFertileStrengthRemoval(cell.CellIndex, cell.StrengthToRemove);
            if (removal.RemovedEntry) depleted++;
        }

        LastSummary = new TimberbornFertileAshCollectionSummary(
            GathererPostCount: adapterResult.GathererPostCount,
            CandidateCellCount: adapterResult.CandidateCellCount,
            ReachableCellCount: adapterResult.ReachableCellCount,
            CollectedGoodCount: adapterResult.CollectedGoodCount,
            DepletedAshCellCount: depleted,
            SkippedTaintedOrSpentCellCount: skippedTaintedOrSpent);

        if (LastSummary.GathererPostCount > 0 ||
            LastSummary.CandidateCellCount > 0 ||
            LastSummary.CollectedGoodCount > 0)
        {
            _logSink.StepInfo(LastSummary.ToLogToken(tick));
        }

        return LastSummary;
    }

    public void Clear()
    {
        LastSummary = TimberbornFertileAshCollectionSummary.Empty;
    }
}
