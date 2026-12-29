using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireBell;

// The explanation belongs to a particular unused bucket. The camera button
// separately checks whether that hazard can still be seen at the destination.
internal readonly record struct BlockedThrow(BlockedApproach Spot, RouteHazard Cause)
{
    internal string Message => "Wildfire.Brigade.Blocked." + Cause;

    internal static BlockedThrow? Inspect(BorrowedWaterTrip trip, FireSafetyField field)
    {
        var spot = new BlockedApproach(trip.FireCell, FireSafetyField.Point(trip.Approach));
        return spot.Inspect(field) is { } site ? new(spot, site.Hazard) : null;
    }
}

internal enum BellStandby { NoKeeper, Disconnected, OffDuty, AwaitingKeeper, NoEntrance, Unavailable, Error, Watching, StorageFull, NoParticipation, NoCrew, NoVolunteer, OutOfRange, NoApproach, NoStorage, NoShore, NoBackup, Rechecking }

// Read the trips when the panel asks. The half-second search for new offers
// can end before a volunteer has finished walking back to work.
internal readonly record struct BrigadeReport(BrigadeActivity Crew, BellStandby Standby, int Pending, bool Burning)
{
    // Independent water returns use storage space, never a brigade slot.
    internal int Incoming { get; init; } = 0;
    internal BlockedThrow? Turnback { get; init; } = null;

    // The panel sees new flames before the next search for volunteers.
    // Leave the keeper's actual alarm and outstanding offers alone.
    internal BrigadeReport ForPanel(int burningTiles) =>
        burningTiles > 0 && Crew == default && Standby == BellStandby.Watching
            ? this with { Standby = BellStandby.Rechecking } : this;

    internal BlockedApproach? KeeperObstruction { get; init; } = null;

    // Replace the generic arrival message while the road is blocked.
    // If volunteers are still returning, retain their own line as well.
    internal string? PostWarning => Standby switch
    {
        BellStandby.AwaitingKeeper when KeeperObstruction.HasValue => "Wildfire.FireBell.NoEntry",
        BellStandby.NoKeeper or BellStandby.AwaitingKeeper or BellStandby.OffDuty or BellStandby.Disconnected
            when Crew != default => "Wildfire.FireBell." + Standby,
        _ => null
    };
}

internal readonly record struct BrigadeActivity(int Fetching, int Delivering, int Returning, int WithWater = 0, int Detouring = 0)
{
    internal int FromTanks { get; private init; } = 0;

    internal BrigadeActivity Include(BorrowedDutyPhase phase, bool hasWater = false, bool detouring = false,
        bool fromTank = false) => phase switch
    {
        BorrowedDutyPhase.FetchingWater or BorrowedDutyPhase.AwaitingCredit => this with
        {
            Fetching = Fetching + 1,
            FromTanks = FromTanks + (fromTank ? 1 : 0)
        },
        BorrowedDutyPhase.ApproachingFire => this with
        {
            Delivering = Delivering + 1,
            Detouring = Detouring + (detouring ? 1 : 0)
        },
        BorrowedDutyPhase.AwaitingApplication => this with { Delivering = Delivering + 1 },
        BorrowedDutyPhase.Returning => this with { Returning = Returning + 1, WithWater = WithWater + (hasWater ? 1 : 0) },
        _ => this
    };

    internal string Message(BellStandby standby, int pending, bool burning)
    {
        if (standby == BellStandby.Error) return "Wildfire.FireBell.Error";
        int total = Fetching + Delivering + Returning;
        if (total == 0)
            return pending > 0 && BellAlarm.Calling(standby)
                ? "Wildfire.FireBell.Calling" : "Wildfire.FireBell." + standby;
        if (burning && standby == BellStandby.NoVolunteer && total == Returning && Returning == FireBellStation.BrigadeLimit)
            return WithWater > 0 ? "Wildfire.FireBell.AllReturningWithWater" : "Wildfire.FireBell.AllReturning";
        if (total > 1) return WithWater > 0 ? "Wildfire.FireBell.CrewWithWater" : "Wildfire.FireBell.Crew";
        if (Returning > 0) return WithWater > 0 ? "Wildfire.FireBell.ReturningWithWater" : "Wildfire.FireBell.Returning";
        if (Detouring > 0) return "Wildfire.FireBell.Detour";
        if (FromTanks > 0) return "Wildfire.FireBell.FetchingTank";
        return Fetching > 0 ? "Wildfire.FireBell.Fetching" : "Wildfire.FireBell.Delivering";
    }
}
