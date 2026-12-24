using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

public sealed class TimberbornBeaverFieldExposureQaTarget
{
    private TimberbornBeaverFieldExposureQaTarget() { }

    public TimberbornBeaverPositionSample? Beaver { get; private init; }
    public int? CellIndex { get; private init; }
    public IReadOnlyList<int> CellIndices { get; private init; } = Array.Empty<int>();
    public int SampledBeaverCount { get; private init; }
    public int SkippedNoPositionApiCount { get; private init; }
    public string UnavailableReason { get; private init; } = "none";

    internal static TimberbornBeaverFieldExposureQaTarget Select(
        FireGrid grid, ITimberbornBeaverPositionProvider provider)
    {
        // A command can arrive between fire steps, after a resident has moved.
        var positions = provider.GetPositions(grid);
        if (!positions.IsAvailable)
            return Unavailable(positions.UnavailableReason, positions.SkippedNoPositionApiCount);

        var candidates = new List<BeaverNeighborhood>(positions.Beavers.Count);
        BeaverNeighborhood.Collect(grid, positions, candidates);
        if (candidates.Count == 0)
            return Unavailable("no_sampled_beaver_candidate_cells", positions.SkippedNoPositionApiCount);

        var selected = candidates
            .OrderBy(candidate => candidate.Beaver.BeaverId, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.CellIndices.Min())
            .First();
        return Available(grid, selected, candidates.Count);
    }

    internal static TimberbornBeaverFieldExposureQaTarget Available(
        FireGrid grid, BeaverNeighborhood selected, int sampledBeaverCount)
    {
        var beaver = selected.Beaver;
        // Repeated dispatches and the status report must keep the same
        // footprint even if the caller reuses its selection buffer.
        var cells = Array.AsReadOnly(selected.CellIndices.ToArray());
        int center = grid.ToIndex(beaver.X, beaver.Y, beaver.Z);
        return new TimberbornBeaverFieldExposureQaTarget
        {
            Beaver = beaver,
            CellIndex = cells.Contains(center) ? center : cells.Min(),
            CellIndices = cells,
            SampledBeaverCount = sampledBeaverCount,
        };
    }

    internal static TimberbornBeaverFieldExposureQaTarget Unavailable(string reason, int skippedNoPositionApiCount) =>
        new()
        {
            UnavailableReason = string.IsNullOrWhiteSpace(reason) ? "beaver_position_unavailable" : reason,
            SkippedNoPositionApiCount = skippedNoPositionApiCount,
        };
}
