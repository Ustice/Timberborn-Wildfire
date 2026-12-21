namespace Wildfire.Timberborn.FireResponse;

public readonly record struct WardenStationViewState(bool UnsafeResourceState, bool Finished, bool Operational,
    bool ResponseEnabled, int AssignedWorkers, bool Restocking, WardenPhase Phase, WardenResponseReason Reason)
{
    internal bool Hot { get; init; } = false;
    internal bool Damaged { get; init; } = false;
    internal bool Disconnected { get; init; } = false;
    internal bool OffDuty { get; init; } = false;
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
        if (state.Restocking && state.Phase == WardenPhase.Idle)
        {
            if (state.FetchingFoam)
                return fireInRange ? "Wildfire.Warden.FoamDuringFire" : "Wildfire.Warden.FetchingFoam";
            return fireInRange ? "Wildfire.Warden.RestockingDuringFire" : "Wildfire.Warden.Restocking";
        }
        return state.Phase switch
        {
            WardenPhase.Idle when state.OffDuty => "Wildfire.Warden.OffDuty",
            WardenPhase.Idle when state.EntryBlocked => "Wildfire.Warden.NoEntry",
            WardenPhase.Idle when !state.WaterAvailable && state.WaterRouteBlocked &&
                state.Reason is WardenResponseReason.NoWater or WardenResponseReason.NoFire or WardenResponseReason.OutOfRange
                => "Wildfire.Warden.UnsafeWater",
            // The locator already sees the fire. The worker's last survey
            // can still describe the quiet period just before ignition.
            WardenPhase.Idle when fireInRange && state.Reason is WardenResponseReason.NoFire or WardenResponseReason.OutOfRange =>
                state.WaterAvailable ? "Wildfire.Warden.FireInRange" : "Wildfire.Warden.NoWater",
            WardenPhase.Idle when !state.WaterAvailable &&
                state.Reason is WardenResponseReason.None or WardenResponseReason.NoFire => "Wildfire.Warden.NoWater",
            WardenPhase.Idle when state.Reason == WardenResponseReason.NoWater && state.WaterAvailable =>
                "Wildfire.Warden.WaterAvailable",
            WardenPhase.Retargeting => "Wildfire.Warden.Retargeting",
            WardenPhase.Fetching => "Wildfire.Warden.Fetching",
            WardenPhase.Approaching when state.Detouring => "Wildfire.Warden.ApproachDetour",
            WardenPhase.Approaching => "Wildfire.Warden.Approaching",
            WardenPhase.Applying => "Wildfire.Warden.Preparing",
            WardenPhase.AwaitingApplication => "Wildfire.Warden.Applying",
            _ => ReasonKey(state.Reason, "Ready")
        };
    }

    public static string ReasonKey(WardenResponseReason reason, string fallback) =>
        "Wildfire.Warden." + (reason == WardenResponseReason.None ? fallback : reason.ToString());
}
