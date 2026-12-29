using System.Runtime.InteropServices;

namespace Wildfire.Core;

/// <summary>Opt in only when a cold, stationary field is a fixed point of the backend.
/// CompleteRest advances presentation without writing, swapping or reading any field.
/// Independent writes must invalidate the coordinator before touching a buffer.</summary>
public interface IFireSimRestBackend : IFireSimSnapshotBackend
{
    void CompleteRest(uint tick);
}

/// <summary>Opt in only if external edits update current buffers in place,
/// absolute wetness emits ordered deltas, and material writes report exact
/// before/after receipts. Cold edits must preserve visual and air fields.
/// No buffer swap occurs on this path.</summary>
public interface IFireSimColdEditBackend : IFireSimRestBackend
{
    void CompleteColdEdit(uint tick, int count, int materials);
}

/// <summary>Overwrite only the current packed cells with the supplied new words,
/// in order, or throw. The coordinator proves the old words and ownership on
/// a stationary field before submitting a standalone batch.</summary>
public interface IFireSimWetnessWriter : IFireSimColdEditBackend
{
    int WetnessUploadLimit { get; }
    void UploadWetness(ReadOnlySpan<CellDelta> edits);
}

/// <summary>Optional direct initialization of previously unowned cells.
/// Upload each applied cell, companion, target and slot word to the
/// current planes in order, or throw. No simulation, deltas or swap. The
/// coordinator treats a partial upload as indeterminate.</summary>
public interface IFireSimInitialMaterialWriter : IFireSimColdEditBackend
{
    int InitializationLimit { get; }
    void UploadInitialMaterial(IReadOnlyList<FireSimMaterialCellReceipt> cells);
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

    // Only called on a stationary field. A harvest can reveal soil beneath
    // a deposit, and planting can cover it again without displacing the ash.
    public static bool PreservesAsh(FireSimSnapshot stationary, FireSimMaterialHandoffBatch batch)
    {
        int layer = stationary.Grid.Width * stationary.Grid.Height;
        var air = stationary.TransportFields;
        foreach (var request in batch.Requests)
        {
            int i = request.CellIndex;
            // A change below any deposit wakes transport. This also guarantees
            // the lower neighbor used by SupportsAsh is unchanged by this batch.
            if ((uint)i >= (uint)air.Length || i < air.Length - layer && air[i + layer] != 0) return false;
            if (air[i] == 0) continue;
            if (request.Mode is not (FireSimMaterialHandoffMode.Baseline or FireSimMaterialHandoffMode.Fresh) ||
                !SupportsAsh(stationary, i, (ushort)request.PackedMaterial, request.CompanionMaterial)) return false;
        }
        return true;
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

        // Check nearby heat and air together so a plume near the start can
        // still wake a large field without reading the entire fire plane.
        const int batchSize = 16 * 1024;
        for (int start = 0; start < state.Cells.Length;)
        {
            int count = Math.Min(batchSize, state.Cells.Length - start);
            if (PackedCell.HasHeatOrFlame(state.Cells.AsSpan(start, count)) ||
                !HasOnlyLandedAsh(state, start, count)) return false;
            start += count;
        }
        return true;
    }

    private static bool HasOnlyLandedAsh(FireSimSnapshot state, int start, int count)
    {
        // Skip only empty transport words. Each nonzero cell still needs its
        // own canonical packing and support check, including contaminated ash.
        var pairs = MemoryMarshal.Cast<uint, ulong>(state.TransportFields.AsSpan(start, count));
        for (int pair = PackedFieldScan.Find(pairs, 0, ulong.MaxValue); pair < pairs.Length;
             pair = PackedFieldScan.Find(pairs, pair + 1, ulong.MaxValue))
        {
            int i = start + pair * 2;
            if (!EmptyOrLandedAsh(state, i) || !EmptyOrLandedAsh(state, i + 1)) return false;
        }
        return count % 2 == 0 || EmptyOrLandedAsh(state, start + count - 1);
    }

    private static bool EmptyOrLandedAsh(FireSimSnapshot state, int i)
    {
        uint air = state.TransportFields[i];
        if (air == 0) return true;
        var field = WildfireTransportFieldState.Unpack(air);
        return field.Ash != 0 && field.Steam == 0 && field.Smoke == 0 && !field.Source &&
            field.Pack() == air && SupportsAsh(state, i, state.Cells[i], state.CompanionFields[i]);
    }

    // Mirrors IsAshLandingSurfaceForCell in FireSim.compute.
    private static bool SupportsAsh(FireSimSnapshot state, int i, ushort cell, uint companion)
    {
        if (PackedCell.Terrain(cell) != 0) return true;
        var material = WildfireMaterialFieldState.Unpack(companion).MaterialClass;
        if (material == WildfireMaterialClass.Terrain) return true;
        if (material is not (>= WildfireMaterialClass.Vegetation and <= WildfireMaterialClass.Infrastructure
            or WildfireMaterialClass.Brush)) return false;
        int below = i - state.Grid.Width * state.Grid.Height;
        return below < 0 || WildfireMaterialFieldState.Unpack(state.CompanionFields[below]).MaterialClass != material;
    }
}
