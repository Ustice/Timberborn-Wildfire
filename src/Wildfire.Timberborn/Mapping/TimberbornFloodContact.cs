using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mapping;

/// <summary>Project live liquid onto the material that will face this fire step.</summary>
internal static class TimberbornFloodContact
{
    public static void Append(List<FireSimChange> changes, TimberbornInitialEnvironmentCapture environment,
        FireSimSnapshot simulation, FireSimMaterialHandoffBatch? handoff, int dryingSeconds = NativeFireClock.DryingSeconds)
    {
        var arrivals = handoff?.Requests.ToDictionary(r => r.CellIndex);
        var drying = DryingCandidates(environment, simulation, arrivals, dryingSeconds);
        foreach (var contact in environment.ReadContacts())
        {
            int index = contact.CellIndex;
            drying?.Remove(index); // Even a saturated cell needs its contact respected.
            ushort cell = simulation.Cells[index];
            if (arrivals != null && arrivals.TryGetValue(index, out var request))
            {
                if (!request.Incoming.IsOwned) continue;
                // Handoffs move fuel but preserve ambient water at the destination.
                // Never reconstitute a partially spent source from its design capacity.
                uint material = request.Mode switch
                {
                    FireSimMaterialHandoffMode.CapturedSource => simulation.Cells[request.SourceCellIndex],
                    FireSimMaterialHandoffMode.Refresh => request.PackedMaterial | (uint)PackedCell.Fuel(cell),
                    _ => request.PackedMaterial
                };
                cell = PackedCell.SetWater((ushort)material, PackedCell.Water(cell));
            }
            else if (simulation.TargetIds[index] == 0) continue;

            if (FloodContact.WetFuel(index, cell) is { } change) changes.Add(change);
        }

        if (drying is null) return;
        // Do not overwrite a queued bucket, user command or restored absolute input.
        foreach (var pending in simulation.PendingChanges) drying.Remove(pending.CellIndex);
        foreach (var change in drying.Values) changes.Add(change);
    }

    private static Dictionary<int, FireSimChange>? DryingCandidates(TimberbornInitialEnvironmentCapture environment,
        FireSimSnapshot simulation, Dictionary<int, FireSimMaterialHandoffRequest>? arrivals, int dryingSeconds)
    {
        Dictionary<int, FireSimChange>? candidates = null;
        int first = PassiveDrying.FirstCell(simulation.Tick, dryingSeconds);
        for (int offset = 0; offset < dryingSeconds; offset++)
        for (int i = first + offset; i < simulation.Cells.Length; i += PassiveDrying.Interval)
        {
            if (simulation.TargetIds[i] == 0 || PackedCell.Water(simulation.Cells[i]) == 0 ||
                arrivals?.ContainsKey(i) == true) continue;
            var ambient = SoilWetness(environment.SoilSurfaces, i);
            if (PassiveDrying.DryFuel(i, simulation.Cells[i], ambient) is { } change)
                (candidates ??= new()).Add(i, change);
        }
        return candidates;
    }

    private static byte SoilWetness(IReadOnlyList<TimberbornSurfaceSoilSample> surfaces, int index)
    {
        // Capture validates ascending, unique 3D surface indices. Soil at the
        // base must not protect a dry crown or another floor above it.
        int low = 0, high = surfaces.Count - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            var surface = surfaces[middle];
            if (surface.CellIndex == index) return TimberbornTerrainAdapter.QuantizeSoilMoisture(surface.Moisture);
            if (surface.CellIndex < index) low = middle + 1;
            else high = middle - 1;
        }
        return 0;
    }
}
