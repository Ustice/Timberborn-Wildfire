using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mapping;

/// <summary>Project live water and soil moisture onto the material that will face this fire step.</summary>
internal sealed class TimberbornFloodContact
{
    private readonly FireSimSnapshot _simulation;
    private (TimberbornInitialEnvironmentCapture Field, List<FireSimChange> Changes)? _preview;

    internal TimberbornFloodContact(FireSimSnapshot simulation) => _simulation = simulation;

    // A single settled dispatch owns this plan. The field worker can finish
    // the common case while the game thread is still checking fuel owners.
    internal void Prepare(TimberbornInitialEnvironmentCapture field) =>
        _preview = (field, Plan(field, null));

    // Each transfer replaces the decision for exactly one destination. A
    // departure leaves no fuel. Dry incoming fuel skips passive exchange
    // until the next rotation. Either way discard the old owner's command.
    // Flooded arrivals need the full plan with the actual incoming fuel.
    private bool TryReconcilePreview(TimberbornInitialEnvironmentCapture field,
        FireSimMaterialHandoffBatch? handoff, List<FireSimChange> preview)
    {
        if (handoff is null) return true;
        HashSet<int>? replaced = null;
        foreach (var request in handoff.Requests)
        {
            int cell = request.CellIndex;
            if (request.Incoming.IsOwned && field.HasLiquidAt(cell)) return false;
            if (preview.Count != 0 && _simulation.TargetIds[cell] != 0)
                (replaced ??= new()).Add(cell);
        }
        if (replaced is not null) preview.RemoveAll(change => replaced.Contains(change.CellIndex));
        return true;
    }

    // Both paths wait for the game thread to accept this exact native read.
    internal void AppendValidated(List<FireSimChange> changes, TimberbornInitialEnvironmentCapture field,
        FireSimMaterialHandoffBatch? handoff, Action validate)
    {
        var preview = _preview;
        _preview = null;
        List<FireSimChange> planned;
        if (preview is { } ready && ReferenceEquals(ready.Field, field) &&
            TryReconcilePreview(field, handoff, ready.Changes))
        {
            validate();
            planned = ready.Changes;
        }
        else planned = SettledFieldWorker.ReadAlongside(() => Plan(field, handoff), validate, out _);
#if WILDFIRE_VERIFY_PROJECTION
        if (!planned.SequenceEqual(Plan(field, handoff)))
            throw new InvalidOperationException("Concurrent moisture exchange differs from the serial projection.");
#endif
        changes.AddRange(planned);
    }

    private List<FireSimChange> Plan(TimberbornInitialEnvironmentCapture field, FireSimMaterialHandoffBatch? handoff)
    {
        var contacts = new List<FireSimChange>();
        Append(contacts, field, _simulation, handoff);
        return contacts;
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
