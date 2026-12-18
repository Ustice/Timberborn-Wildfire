using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mapping;

/// <summary>Project live water and soil moisture onto the material that will face this fire step.</summary>
internal static class TimberbornFloodContact
{
    // Only the locked simulation snapshot, copied environment and immutable
    // handoff reach the worker. The game thread finishes native validation.
    // Neither failure can publish a partial list or outlive the borrowed field.
    internal static void AppendAlongside(List<FireSimChange> changes, TimberbornInitialEnvironmentCapture environment,
        FireSimSnapshot simulation, FireSimMaterialHandoffBatch? handoff, Action validate)
    {
        List<FireSimChange> Plan()
        {
            var contacts = new List<FireSimChange>();
            Append(contacts, environment, simulation, handoff);
            return contacts;
        }

        var planned = SettledFieldWorker.ReadAlongside(Plan, validate, out _);
#if WILDFIRE_VERIFY_PROJECTION
        if (!planned.SequenceEqual(Plan()))
            throw new InvalidOperationException("Concurrent moisture exchange differs from the serial projection.");
#endif
        changes.AddRange(planned);
    }

    public static void Append(List<FireSimChange> changes, TimberbornInitialEnvironmentCapture environment,
        FireSimSnapshot simulation, FireSimMaterialHandoffBatch? handoff, int dryingSeconds = NativeFireClock.DryingSeconds)
    {
        var arrivals = handoff?.Requests.ToDictionary(r => r.CellIndex);
        var passive = MoistureCandidates(environment, simulation, arrivals, dryingSeconds);
        foreach (var contact in environment.ReadContacts())
        {
            int index = contact.CellIndex;
            byte uptake = FloodContact.Uptake(contact.OverlapDepth);
            if (uptake == 0) continue;
            passive?.Remove(index); // Even a saturated cell needs its contact respected.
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

            if (FloodContact.WetFuel(index, cell, uptake, simulation.PendingChanges) is { } change)
                changes.Add(change);
        }

        if (passive is null) return;
        // Do not overwrite a queued bucket, user command or restored absolute input.
        foreach (var pending in simulation.PendingChanges) passive.Remove(pending.CellIndex);
        foreach (var change in passive.Values) changes.Add(change);
    }

    private static Dictionary<int, FireSimChange>? MoistureCandidates(TimberbornInitialEnvironmentCapture environment,
        FireSimSnapshot simulation, Dictionary<int, FireSimMaterialHandoffRequest>? arrivals, int dryingSeconds)
    {
        Dictionary<int, FireSimChange>? candidates = null;
        int first = PassiveDrying.FirstCell(simulation.Tick, dryingSeconds);
        for (int offset = 0; offset < dryingSeconds; offset++)
        for (int i = first + offset; i < simulation.Cells.Length; i += PassiveDrying.Interval)
        {
            if (simulation.TargetIds[i] == 0 || arrivals?.ContainsKey(i) == true) continue;
            var soil = TimberbornTerrainAdapter.QuantizeSoilMoisture(environment.SoilMoistureAt(i));
            if (soil == PackedCell.Water(simulation.Cells[i])) continue;
            var material = WildfireMaterialFieldState.Unpack(simulation.CompanionFields[i]).MaterialClass;
            if (PassiveDrying.Exchange(i, simulation.Cells[i], soil, material) is { } change)
                (candidates ??= new()).Add(i, change);
        }
        return candidates;
    }
}
