using Candidate = Wildfire.Timberborn.Ash.TimberbornFertileAshCollectionCandidate;

namespace Wildfire.Timberborn.Qa;

internal readonly record struct GathererRange(int Flags, int Deposits, int FlagsNearAsh, int SkippedTaintedOrSpent)
{
    // Older step traces call the number of nearby flags "reachable_cells".
    // Only worker receipts can report actual pickups.
    internal string ToLogToken(uint tick) => new TimberbornFertileAshCollectionSummary(
        Flags, Deposits, FlagsNearAsh, 0, 0, SkippedTaintedOrSpent).ToLogToken(tick);
}

internal sealed class GathererRangeSurvey
{
    private readonly Func<IReadOnlyList<Candidate>, (int Total, int Nearby)> _countFlags;

    public GathererRangeSurvey(Func<IReadOnlyList<Candidate>, (int Total, int Nearby)> countFlags) =>
        _countFlags = countFlags;

    internal GathererRange Last { get; private set; }

    internal void Sample(IReadOnlyDictionary<int, TimberbornAshFieldEntry> entries)
    {
        var (deposits, skipped) = FertileAshCandidates.Select(entries);
        var (total, nearby) = deposits.Count == 0 ? (0, 0) : _countFlags(deposits);
        Last = new(total, deposits.Count, nearby, skipped);
    }
}
