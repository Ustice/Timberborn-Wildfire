namespace Wildfire.Core;

public static class ExplosionSmoke
{
    // The atmosphere loses one level per step. Start below the four-level
    // fallout threshold. Never replace another plume or change its toxicity.
    public static FireSimChange? Demolition(int cell, WildfireTransportFieldState air) =>
        air.Smoke == 0 ? new FireSimChange(cell, SetSmoke: 3) : null;

    // Cores add a single impulse per footprint cell. Never manufacture fuel
    // or force a burning level in the crater.
    public static FireSimChange UnstableCore(int cell) => new(cell, AddHeat: 15, SetSmoke: 7);

    // A storage fire is already hot. Saturate only the blast origin so an
    // existing plume cannot be thinned. Pollution is a separate input.
    public static FireSimChange StoredGoods(int origin) => new(origin, SetSmoke: 7);
}
