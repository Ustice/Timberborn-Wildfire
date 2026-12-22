using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

// The four choices that matter to ash gathering. Timberborn owns the
// particular plant selected by the player.
internal enum GatheringPriority { Balanced, PlantsFirst, FertileAsh, ContaminatedAsh }

internal static class GatheringPriorities
{
    internal static WildfireAshQuality AshGrade(this GatheringPriority priority) => priority switch
    {
        GatheringPriority.FertileAsh => WildfireAshQuality.Fertile,
        GatheringPriority.ContaminatedAsh => WildfireAshQuality.Tainted,
        _ => WildfireAshQuality.None
    };
}

// A specific ash order remains exclusive between grades. Otherwise both
// deposits compete by distance, subject to room for the actual good.
internal readonly record struct AshCandidates(WildfireAshQuality Priority, bool RoomForFertile, bool RoomForTainted)
{
    internal bool Any => Accepts(WildfireAshQuality.Fertile) || Accepts(WildfireAshQuality.Tainted);
    internal bool Accepts(WildfireAshQuality grade) =>
        (Priority == WildfireAshQuality.None || Priority == grade) && grade switch
        {
            WildfireAshQuality.Fertile => RoomForFertile,
            WildfireAshQuality.Tainted => RoomForTainted,
            _ => false
        };
}

internal enum AshTurn { Search, CheckPlantsFirst, Skip }

// Transient scheduling only. The executor still owns every trip and receipt.
internal sealed class AshGatheringPolicy
{
    private const int RetryAfterRevisions = 6;
    private bool _owesPlantTurn;
    private long? _lastMiss;

    internal AshTurn NextTurn(GatheringPriority priority, long revision)
    {
        bool owesPlantTurn = _owesPlantTurn;
        _owesPlantTurn = false;

        if (priority.AshGrade() != WildfireAshQuality.None) return AshTurn.Search;
        if (_lastMiss is { } miss && revision >= miss && revision - miss < RetryAfterRevisions)
            return AshTurn.Skip;

        // With PlantsFirst the native search has already declined this turn.
        return priority == GatheringPriority.Balanced && owesPlantTurn
            ? AshTurn.CheckPlantsFirst
            : AshTurn.Search;
    }

    internal void NoTarget(long revision) => _lastMiss = revision;

    internal void Started(GatheringPriority priority)
    {
        _owesPlantTurn = priority.AshGrade() == WildfireAshQuality.None;
        _lastMiss = null;
    }
}
