namespace Wildfire.Timberborn.FireResponse;

public readonly record struct WardenStationViewState(bool UnsafeResourceState, bool Finished, bool Operational,
    bool ResponseEnabled, int AssignedWorkers, bool Restocking, WardenPhase Phase, WardenResponseReason Reason)
{
    public bool Watching { get; init; } = false;
}

public static class WardenStationPresentation
{
    internal static float GaugeHeight(int units) =>
        .72f * Math.Clamp(units, 0, WardenStation.WaterCapacity) / WardenStation.WaterCapacity;

    public static string StatusKey(WardenStationViewState state, bool fireInRange = false)
    {
        if (state.UnsafeResourceState) return "Wildfire.Resources.Recovery";
        if (!state.Finished) return "Wildfire.Warden.Construction";
        // Returning remains useful information even after pausing the station or disabling fire.
        if (state.Phase == WardenPhase.Returning) return "Wildfire.Warden.Returning";
        if (!state.Operational) return "Wildfire.Warden.Paused";
        if (!state.ResponseEnabled) return "Wildfire.Warden.Disabled";
        if (state.AssignedWorkers == 0) return "Wildfire.Warden.NoWorker";
        if (state.Restocking && state.Phase == WardenPhase.Idle)
            return fireInRange ? "Wildfire.Warden.RestockingDuringFire" : "Wildfire.Warden.Restocking";
        return state.Phase switch
        {
            WardenPhase.Fetching => "Wildfire.Warden.Fetching",
            WardenPhase.Approaching => "Wildfire.Warden.Approaching",
            WardenPhase.Applying => "Wildfire.Warden.Preparing",
            WardenPhase.AwaitingApplication => "Wildfire.Warden.Applying",
            WardenPhase.Idle when state.Watching && state.Reason == WardenResponseReason.NoFire =>
                "Wildfire.Warden.Watching",
            _ => ReasonKey(state.Reason, "Ready")
        };
    }

    public static string ReasonKey(WardenResponseReason reason, string fallback) =>
        "Wildfire.Warden." + (reason == WardenResponseReason.None ? fallback : reason.ToString());
}
