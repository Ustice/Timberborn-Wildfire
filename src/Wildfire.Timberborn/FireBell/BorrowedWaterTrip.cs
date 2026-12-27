using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

// The same pickup follows a bucket from the workplace offer through a save.
// A full bucket can resume without a pickup or a surviving return store.
// The volunteer still owns the recovery assignment until the water is spent.
internal abstract record BucketPickup(Vector3 Point);
internal sealed record ShorePickup(TimberbornNaturalWaterSource Source, Vector3 Point) : BucketPickup(Point);
internal sealed record TankPickup(Inventory Tank, Vector3 Point) : BucketPickup(Point);

/// <summary>One finite intent; native source and equipment own all quantities.</summary>
internal sealed record BorrowedWaterTrip(NaturalWaterSourceFactory Sources, BucketPickup? Pickup,
    int FireCell, Vector3 Approach, Inventory? ReturnInventory, Func<bool>? Authorization = null)
{
    internal FireBellStation? Bell { get; init; }
    // A tank pickup always returns to that same inventory first. Once
    // filled, the bucket no longer depends on permission at the source.
    internal bool FromTank => Pickup is TankPickup;
    internal TimberbornNaturalWaterSource? Source => (Pickup as ShorePickup)?.Source;
    internal Vector3 PickupPoint => Pickup?.Point ?? default;
    internal bool Rerouted { get; init; }
    internal DeliveryDetour? Bypass { get; private init; }
    internal Vector3 NextStop => Bypass?.First ?? Approach;
    internal bool Authorized => Authorization?.Invoke() ?? true; // Explicit QA trips have their separate admission gate.
    // Waiting actors may use credited water after the river column drains; pickup enforces actual availability.
    internal bool SourceUsable => Source is not null && Sources.IsAccessible(Source, PickupPoint);
    internal bool CanFetch => Source is { } source && SourceUsable && (Bell is null || Sources.CanFill(source));
    internal bool TargetUsable(FireSafetyField field) => TargetUsable(field, out _);

    internal bool TargetUsable(FireSafetyField field, out Vector3 center) =>
        TryBurningCenter(field, out center) && WardenTargetSelector.InReach(center, Approach) &&
        field.ClearDrop(center, Approach) && field.SafePosition(Approach);

    private bool TryBurningCenter(FireSafetyField field, out Vector3 center)
    {
        center = default;
        if (!field.Ready || !field.TryObserve(out var observation) || !observation.CanSuppress(FireCell)) return false;
        var coordinate = new FireGrid(observation.Width, observation.Height, observation.Depth).FromIndex(FireCell);
        center = new Vector3(coordinate.X + .5f, coordinate.Z, coordinate.Y + .5f);
        return true;
    }

    internal BorrowedWaterTrip? Redirect(Vector3 origin, Vector3 from) =>
        Bell is not null && Bell && Authorization is not null && Authorized &&
        Bell.Mobilization.TryRedirect(Bell, origin, from, out var target)
            ? this with { FireCell = target.CellIndex, Approach = target.Approach }
            : null;

    // Verified banks and completed approaches are tile centers. A volunteer
    // can aim at a different flame without moving, including when a teammate
    // has already put out the original target. Never grant a second journey.
    internal BorrowedWaterTrip? AimFrom(FireSafetyField field, Vector3 origin, Vector3 station,
        Vector3 footing, Vector3 actual) =>
        field.AtSafeEndpoint(actual, footing) ? Aim(field, origin, station, footing, actual) : null;

    // Planning only. Keep the active walk, including the single reroute limit.
    // The executor still checks arrival and actual reach before spending water.
    internal BorrowedWaterTrip? KeepApproach(FireSafetyField field, Vector3 origin, Vector3 station) =>
        Authorization is not null && Authorized ? Aim(field, origin, station, Approach, Approach) : null;

    private BorrowedWaterTrip? Aim(FireSafetyField field, Vector3 origin, Vector3 station, Vector3 footing, Vector3 actual)
    {
        const float range = FireBellStation.ResponseRange;
        if ((footing - origin).sqrMagnitude > range * range || !field.SafePosition(footing) ||
            !field.TryObserve(out var observation)) return null;
        int chosen = WardenTargetSelector.ClosestFlame(field, observation, station, range, footing, actual);
        return chosen < 0 ? null : this with { FireCell = chosen, Approach = footing };
    }

    // Only a filled bucket gets this search. Prefer an accessible throwing
    // position to spending the rest of the duty walking around smoke.
    internal BorrowedWaterTrip? Reroute(FireSafetyField field, Vector3 origin, Vector3 current)
    {
        if (Rerouted || Authorization is null || !Authorized) return null;
        if (AlternateApproach(field, origin, current) is { } direct) return direct;
        if (Redirect(origin, current) is { } edge) return edge with { Rerouted = true };
        if (!CanBypass(field, origin) || !field.TryPlanDelivery(current, Approach, out var route) ||
            !route.Via.HasValue) return null;
        return this with { Rerouted = true, Bypass = route.Via };
    }

    private bool CanBypass(FireSafetyField field, Vector3 origin) =>
        (Approach - origin).sqrMagnitude <= FireBellStation.ResponseRange * FireBellStation.ResponseRange &&
        TargetUsable(field);

    // Recheck the remaining legs instead of adding new bends on reload.
    // A clear direct path can take the worker to the original stop.
    internal BorrowedWaterTrip? ResumeBypass(FireSafetyField field, Vector3 origin, Vector3 current, DeliveryDetour saved)
    {
        if (!Rerouted || Authorization is null || !Authorized || !CanBypass(field, origin)) return null;
        if (field.SafeRoute(current, Approach)) return this with { Bypass = null };
        var remaining = field.AtSafeEndpoint(current, saved.First) ? saved.Next : saved;
        if (remaining is not { } bend || !field.SafeRoute(current, bend.First) ||
            (bend.Second is { } second && !field.SafeRoute(bend.First, second)) ||
            !field.SafeRoute(bend.Second ?? bend.First, Approach)) return null;
        return this with { Bypass = bend };
    }

    internal BorrowedWaterTrip AfterBend() => Bypass is { } bend
        ? this with { Bypass = bend.Next }
        : throw new InvalidOperationException("Already on the final approach.");

    // A route admitted before collection may be buried in smoke by pickup.
    // Keep the same fire, district, source, return binding and duty deadline.
    internal BorrowedWaterTrip? AlternateApproach(FireSafetyField field, Vector3 origin, Vector3 current)
    {
        if (Rerouted || Authorization is null || !Authorized || !TryBurningCenter(field, out var center)) return null;
        var best = VolunteerRoutes.AlternateStop(field, origin, current, center, Approach);
        return best.HasValue ? this with { Approach = best.Value, Rerouted = true } : null;
    }
}
