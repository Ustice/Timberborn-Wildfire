namespace Wildfire.Timberborn.FireResponse;

public readonly record struct WardenStationViewState(bool UnsafeResourceState, bool Finished, bool Operational,
    bool ResponseEnabled, int AssignedWorkers, bool Restocking, WardenPhase Phase, WardenResponseReason Reason)
{
    internal bool Hot { get; init; } = false;
    internal bool Damaged { get; init; } = false;
    internal bool Disconnected { get; init; } = false;
    internal bool OffDuty { get; init; } = false;
    internal bool AwayFromStation { get; init; } = false;
    internal bool EntryBlocked { get; init; } = false;
    internal bool WaterRouteBlocked { get; init; } = false;
    internal bool WaterAvailable { get; init; } = false;
    internal bool FetchingFoam { get; init; } = false;
    internal bool Detouring { get; init; } = false;
}

public static class WardenStationPresentation
{
    // Foam buys the first application without consuming the water. The
    // second application still needs the original unit in the tank.
    internal static string TankKey(bool loaded, bool primed) =>
        !loaded ? "Wildfire.Warden.TankEmpty" :
        primed ? "Wildfire.Warden.TankFoam" : "Wildfire.Warden.TankWater";

    internal static float GaugeHeight(int units) =>
        .72f * Math.Clamp(units, 0, WardenStation.WaterCapacity) / WardenStation.WaterCapacity;

    public static string StatusKey(WardenStationViewState state, bool fireInRange = false)
    {
        if (state.UnsafeResourceState) return "Wildfire.Resources.Recovery";
        if (!state.Finished) return "Wildfire.Warden.Construction";
        if (state.Hot) return "Wildfire.Warden.Hot";
        if (state.Damaged) return "Wildfire.Warden.Damaged";
        // Returning remains useful information even after pausing the station or disabling fire.
        if (state.Phase == WardenPhase.Returning)
            return state.Detouring ? "Wildfire.Warden.ReturnDetour" : "Wildfire.Warden.Returning";
        if (!state.Operational) return "Wildfire.Warden.Paused";
        if (!state.ResponseEnabled) return "Wildfire.Warden.Disabled";
        if (state.AssignedWorkers == 0)
            return state.Disconnected ? "Wildfire.Warden.Disconnected" : "Wildfire.Warden.NoWorker";
        return state.Phase switch
        {
            WardenPhase.Idle => IdleStatus(state, fireInRange),
            WardenPhase.Retargeting => "Wildfire.Warden.Retargeting",
            WardenPhase.Fetching => "Wildfire.Warden.Fetching",
            WardenPhase.Approaching when state.Detouring => "Wildfire.Warden.ApproachDetour",
            WardenPhase.Approaching => "Wildfire.Warden.Approaching",
            WardenPhase.Applying => "Wildfire.Warden.Preparing",
            WardenPhase.AwaitingApplication => "Wildfire.Warden.Applying",
            _ => ReasonKey(state.Reason, "Ready")
        };
    }

    private static string IdleStatus(WardenStationViewState state, bool fireInRange)
    {
        if (state.Restocking)
        {
            if (state.FetchingFoam)
                return fireInRange ? "Wildfire.Warden.FoamDuringFire" : "Wildfire.Warden.FetchingFoam";
            return fireInRange ? "Wildfire.Warden.RestockingDuringFire" : "Wildfire.Warden.Restocking";
        }
        if (state.OffDuty) return "Wildfire.Warden.OffDuty";
        if (state.EntryBlocked) return "Wildfire.Warden.NoEntry";
        if (!state.WaterAvailable && state.WaterRouteBlocked &&
            state.Reason is WardenResponseReason.NoWater or WardenResponseReason.NoFire or WardenResponseReason.OutOfRange)
            return "Wildfire.Warden.UnsafeWater";
        if (state.Reason == WardenResponseReason.NoWater && state.WaterAvailable)
            return "Wildfire.Warden.WaterAvailable";

        // The locator can see a new fire before the first survey or between surveys.
        // An on-duty Warden can respond from outside, but still needs time to reach the water.
        if (state.Reason is WardenResponseReason.None or WardenResponseReason.NoFire ||
            (fireInRange && state.Reason == WardenResponseReason.OutOfRange))
        {
            if (!state.WaterAvailable) return "Wildfire.Warden.NoWater";
            if (state.AwayFromStation)
                return fireInRange ? "Wildfire.Warden.AwayDuringFire" : "Wildfire.Warden.Away";
            if (fireInRange) return "Wildfire.Warden.FireInRange";
        }
        return ReasonKey(state.Reason, "Ready");
    }

    public static string ReasonKey(WardenResponseReason reason, string fallback) =>
        "Wildfire.Warden." + (reason == WardenResponseReason.None ? fallback : reason.ToString());
}
