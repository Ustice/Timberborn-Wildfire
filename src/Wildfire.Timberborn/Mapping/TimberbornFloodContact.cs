using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Mapping;

// A dispatch needs only ordered liquid contacts and the exact soil levels
// queried by its drying group. A partial read must never masquerade as a
// complete environment, which also carries terrain and contamination.
internal interface IFuelMoisture
{
    // With a target map, readers may skip water in cells without owners.
    IEnumerable<TimberbornInitialLiquidContact> ReadContacts(uint[]? targetIds);
    float SoilMoistureAt(int cell);
}

public sealed partial class TimberbornInitialEnvironmentCapture : IFuelMoisture
{
    IEnumerable<TimberbornInitialLiquidContact> IFuelMoisture.ReadContacts(uint[]? targetIds) => ReadContacts(targetIds);
    float IFuelMoisture.SoilMoistureAt(int cell) => SoilMoistureAt(cell);
}

/// <summary>Plan water, soil and ash inputs for one settled fire step.</summary>
internal sealed class TimberbornFloodContact
{
    private readonly record struct Exchange(List<FireSimChange> Changes, List<FireSimSoilChange>? Soil);
    private readonly FireSimSnapshot _simulation;
    private readonly int[] _workedSoil;
    private (TimberbornInitialEnvironmentCapture Field, Exchange Plan)? _preview;

    internal TimberbornFloodContact(FireSimSnapshot simulation, int[] workedSoil)
    {
        _simulation = simulation;
        _workedSoil = workedSoil;
    }

    // A single settled dispatch owns this plan. The field worker can finish
    // the common case while the game thread is still checking fuel owners.
    internal void Prepare(TimberbornInitialEnvironmentCapture field) =>
        _preview = (field, Plan(field, null));

    // This only schedules work. PreservesPreview checks the actual snapshot.
    internal static bool ShouldPrepareAfter(FireSimMaterialHandoffBatch? previous) =>
        previous is null || previous.Requests.All(static request => !request.Expected.IsOwned);

    // An unowned cell had no wetting or drying command in the preview.
    // New material skips passive exchange on arrival, but can get flooded.
    private bool PreservesPreview(TimberbornInitialEnvironmentCapture field, FireSimMaterialHandoffBatch? handoff)
    {
        if (handoff is null) return true;
        foreach (var request in handoff.Requests)
            if (_simulation.TargetIds[request.CellIndex] != 0 ||
                request.Incoming.IsOwned && field.HasLiquidAt(request.CellIndex)) return false;
        return true;
    }

    // Both paths wait for the game thread to accept this exact native read.
    internal List<FireSimSoilChange>? AppendValidated(List<FireSimChange> changes,
        TimberbornInitialEnvironmentCapture field, FireSimMaterialHandoffBatch? handoff, Action validate)
    {
        var preview = _preview;
        _preview = null;
        Exchange planned;
        if (preview is { } ready && ReferenceEquals(ready.Field, field) && PreservesPreview(field, handoff))
        {
            validate();
            planned = ready.Plan;
        }
        else planned = SettledFieldWorker.ReadAlongside(() => Plan(field, handoff), validate);
#if WILDFIRE_VERIFY_PROJECTION
        var serial = Plan(field, handoff);
        if (!planned.Changes.SequenceEqual(serial.Changes) ||
            (planned.Soil is null ? serial.Soil is not null : serial.Soil is null || !planned.Soil.SequenceEqual(serial.Soil)))
            throw new InvalidOperationException("Concurrent environment inputs differ from the serial projection.");
#endif
        changes.AddRange(planned.Changes);
        return planned.Soil;
    }

    private Exchange Plan(TimberbornInitialEnvironmentCapture field, FireSimMaterialHandoffBatch? handoff)
    {
        var inputs = new EnvironmentInputs(_workedSoil);
        Append(inputs.Changes, field, _simulation, handoff);
        var soil = field.SoilChanges(_simulation, inputs);
        return new(inputs.Changes, soil);
    }

    public static void Append(List<FireSimChange> changes, IFuelMoisture environment,
        FireSimSnapshot simulation, FireSimMaterialHandoffBatch? handoff, int dryingSeconds = NativeFireClock.DryingSeconds)
    {
        var arrivals = handoff?.Requests.ToDictionary(r => r.CellIndex);
        var passive = MoistureCandidates(environment, simulation, arrivals, dryingSeconds);
        // A handoff can introduce fuel where the current target map is empty.
        var targets = arrivals is null ? simulation.TargetIds : null;
        foreach (var contact in environment.ReadContacts(targets))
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

    private static Dictionary<int, FireSimChange>? MoistureCandidates(IFuelMoisture environment,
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
