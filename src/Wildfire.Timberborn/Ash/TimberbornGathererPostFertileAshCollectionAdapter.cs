using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.InventorySystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

/// <summary>Estimates proximity for the QA report. Counts flags once each and never transfers goods.</summary>
public sealed class TimberbornGathererPostFertileAshCollectionAdapter : ITimberbornFertileAshCollectionAdapter
{
    public const int MaxCollectionRangeCells = 16;
    public const int MaxGoodsPerPostPerTick = 1;

    private readonly EntityRegistry _entityRegistry;
    private readonly Func<FireGrid?> _gridProvider;

    // Retain the public constructor. The survey service owns the log.
    public TimberbornGathererPostFertileAshCollectionAdapter(
        EntityRegistry entityRegistry,
        Func<FireGrid?> gridProvider,
        ITimberbornFireLogSink? logSink = null)
    {
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
        _gridProvider = gridProvider ?? throw new ArgumentNullException(nameof(gridProvider));
    }

    public TimberbornFertileAshCollectionAdapterResult Collect(
        uint tick, IReadOnlyList<TimberbornFertileAshCollectionCandidate> candidates)
    {
        if (candidates is null) throw new ArgumentNullException(nameof(candidates));
        var (total, nearby) = CountFlags(candidates);
        return new TimberbornFertileAshCollectionAdapterResult(
            GathererPostCount: total,
            CandidateCellCount: candidates.Count,
            ReachableCellCount: nearby,
            CollectedGoodCount: 0,
            CollectedCells: Array.Empty<TimberbornFertileAshCollectedCell>());
    }

    internal (int Total, int Nearby) CountFlags(IReadOnlyList<TimberbornFertileAshCollectionCandidate> candidates)
    {
        var grid = _gridProvider() ?? throw new InvalidOperationException("Fertile ash collection grid is unavailable.");
        var flags = FlagCenters();
        int nearby = 0;
        foreach (var center in flags)
        {
            if (Nearest(grid, center, candidates) is { Strength: >= TimberbornFertileAshCollectionService.StrengthPerGood })
                nearby++;
        }
        return (flags.Count, nearby);
    }

    private List<(int X, int Y, int Z)> FlagCenters()
    {
        var flags = new List<(int, int, int)>();
        var inventories = new List<Inventory>();
        foreach (var flag in TimberbornEntityComponentCells.ComponentBlockObjects<GathererFlag>(_entityRegistry))
        {
            inventories.Clear();
            flag.Component.GetComponents<Inventory>(inventories);
            if (inventories.Count == 0 || inventories[0] is null) continue;

            var occupied = flag.BlockObject.PositionedBlocks.GetOccupiedCoordinates().ToArray();
            if (occupied.Length == 0) continue;
            // Larger modded footprints use the middle occupied tile in x/y/z order.
            var center = occupied.Length == 1 ? occupied[0] :
                occupied.OrderBy(p => p.x).ThenBy(p => p.y).ThenBy(p => p.z).ElementAt(occupied.Length / 2);
            flags.Add((center.x, center.y, center.z));
        }
        return flags;
    }

    internal static TimberbornFertileAshCollectionCandidate? Nearest(FireGrid grid,
        (int X, int Y, int Z) center, IReadOnlyList<TimberbornFertileAshCollectionCandidate> candidates)
    {
        TimberbornFertileAshCollectionCandidate? best = null;
        int limit = MaxCollectionRangeCells * MaxCollectionRangeCells;
        for (int i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            var (x, y, z) = grid.FromIndex(candidate.CellIndex);
            int dx = x - center.X, dy = y - center.Y, dz = z - center.Z;
            int distance = dx * dx + dy * dy + dz * dz;
            if (distance > limit) continue;
            if (distance == limit && best is { } previous && candidate.CellIndex >= previous.CellIndex) continue;
            best = candidate;
            limit = distance;
        }
        return best;
    }
}
