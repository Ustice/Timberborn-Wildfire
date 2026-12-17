using Wildfire.Core;

namespace Wildfire.Timberborn.Ash;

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

// Transient scheduling only. The executor still owns every trip and receipt.
internal sealed class AshGatheringPolicy
{
    private bool _offerPlants;
    private long _miss = -1;

    internal bool ShouldSearch(bool automatic, long revision)
    {
        bool plants = _offerPlants;
        _offerPlants = false;
        if (!automatic) return true;
        // Avoid scanning every loose deposit on every idle worker tick.
        return !plants && (_miss < 0 || revision < _miss || revision - _miss >= 6);
    }

    internal void NoTarget(long revision) => _miss = revision;

    internal void Started(bool automatic)
    {
        _offerPlants = automatic;
        _miss = -1;
    }
}
