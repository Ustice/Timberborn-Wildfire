using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>Project live liquid onto the material that will face this fire step.</summary>
internal static class TimberbornFloodContact
{
    public static void Append(List<FireSimChange> changes, TimberbornInitialEnvironmentCapture environment,
        FireSimSnapshot simulation, FireSimMaterialHandoffBatch? handoff)
    {
        if (environment.WaterColumns.Count == 0) return;
        var arrivals = handoff?.Requests.ToDictionary(r => r.CellIndex);
        foreach (var contact in TimberbornInitialEnvironmentProjection.ReadContacts(environment))
        {
            int index = contact.CellIndex;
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
    }
}
