namespace Wildfire.Core;

/// <summary>Opt in only when a cold, stationary field is a fixed point of the backend.
/// CompleteRest advances presentation without writing, swapping or reading any field.
/// Independent writes must invalidate the coordinator before touching a buffer.</summary>
public interface IFireSimRestBackend : IFireSimSnapshotBackend
{
    void CompleteRest(uint tick);
}

/// <summary>Opt in only if applying absolute wetness changes updates the current
/// buffer in place and emits ordered deltas, and cold wetness affects neither
/// atmospheric transport nor presentation. No swap occurs on this path.</summary>
public interface IFireSimWetnessBackend : IFireSimRestBackend
{
    void CompleteWetness(uint tick, int count);
}

public static class FireSimRest
{
    // The input field must already be stationary. Wetness alone cannot start
    // combustion, evaporate at zero heat, or change an ash landing surface.
    // Restrict this to one real change per cell so every edit has an unambiguous
    // GPU receipt. Repeated writes, no-ops and mixed commands use the full solver.
    public static CellDelta[]? PredictWetness(FireSimSnapshot stationary, FireSimChange[] changes)
    {
        if (changes.Length == 0) return null;
        var seen = new HashSet<int>();
        var expected = new CellDelta[changes.Length];
        for (int i = 0; i < changes.Length; i++)
        {
            var change = changes[i];
            int index = change.CellIndex;
            if (change.SetWater is not byte water || water > 3 || change != new FireSimChange(index, SetWater: water) ||
                (uint)index >= (uint)stationary.Cells.Length || !seen.Add(index)) return null;
            ushort before = stationary.Cells[index];
            ushort after = PackedCell.SetWater(before, water);
            if (before == after) return null;
            expected[i] = new(index, before, after, stationary.TargetIds[index], stationary.SlotIds[index]);
        }
        return expected;
    }

    // Sufficient conditions for StepCell and BuildAtmosphericField to return their
    // inputs for every seed, wind and tick. Called only on a validated snapshot.
    public static bool IsStationary(FireSimSnapshot state)
    {
        // Maximum flammability is 3. Exclude unusual presets with a zero threshold
        // or a wet ignition penalty capable of wrapping the shader's uint math.
        uint ignition = state.Parameters.IgnitionPoint;
        if (state.PendingChanges.Length != 0 || ignition <= 3 ||
            state.Parameters.FireWaterIgnitionPenalty > (uint.MaxValue - ignition) / 3) return false;

        for (int i = 0; i < state.Cells.Length; i++)
        {
            ushort cell = state.Cells[i];
            if (PackedCell.Heat(cell) != 0 || PackedCell.BurningLevel(cell) != 0) return false;
            uint air = state.TransportFields[i];
            if (air == 0) continue;
            // Stationary ash may be contaminated. Smoke, steam, a lingering source
            // bit or noncanonical packing all require a real transport step.
            var field = WildfireTransportFieldState.Unpack(air);
            if (field.Ash == 0 || field.Steam != 0 || field.Smoke != 0 || field.Source ||
                field.Pack() != air || !Landed(state, i)) return false;
        }
        return true;
    }

    private static bool Landed(FireSimSnapshot state, int i)
    {
        if (PackedCell.Terrain(state.Cells[i]) != 0) return true;
        var material = WildfireMaterialFieldState.Unpack(state.CompanionFields[i]).MaterialClass;
        if (material == WildfireMaterialClass.Terrain) return true;
        if (material is < WildfireMaterialClass.Vegetation or > WildfireMaterialClass.Infrastructure) return false;
        int below = i - state.Grid.Width * state.Grid.Height;
        return below < 0 || WildfireMaterialFieldState.Unpack(state.CompanionFields[below]).MaterialClass != material;
    }
}
