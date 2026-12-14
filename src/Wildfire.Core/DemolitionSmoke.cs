namespace Wildfire.Core;

public static class DemolitionSmoke
{
    // The atmosphere loses one level per step. Start below the four-level
    // fallout threshold. Never replace another plume or change its toxicity.
    public static FireSimChange? At(int cell, WildfireTransportFieldState air) =>
        air.Smoke == 0 ? new FireSimChange(cell, SetSmoke: 3) : null;
}
