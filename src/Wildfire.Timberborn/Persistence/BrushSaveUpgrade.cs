using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

// Run once on native restore, after membership has accounted for removals.
// Change the retained definition. Only a normal GPU handoff can supply fuel.
internal static class BrushSaveUpgrade
{
    internal static (TimberbornOwnedConsequenceSnapshot, TimberbornConsequencePersistenceSnapshot) Apply(
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage,
        TimberbornOwnedRestoreObservation observed, TimberbornMaterialBindingSnapshot bindings, FireSimSnapshot simulation)
    {
        var definitions = history.NativeDefinitions!.Definitions;
        var candidates = new List<(int Owner, int Body)>();
        int current = 0;
        for (int i = 0; i < history.Owners.Count; i++)
        {
            var owner = history.Owners[i];
            if (owner.Retention != OwnedBodyRetention.RetainedBody) continue;
            int index = current++;
            var body = observed.RetainedBodies[index];
            if (body.Shape != TimberbornInitialBodyShape.Brush || owner.Family != NativeBurnTargetFamily.Passive) continue;

            // Reconstruct only the former inert declaration from the confirmed
            // one-cell obstacle. Any previous cost, yield or different role fails.
            var old = new TimberbornInitialMaterialBody(body.EntityId, body.SpecId, TimberbornInitialBodyShape.Unknown,
                body.Footprint, Array.Empty<TimberbornNamedYieldMaterial>(), Array.Empty<TimberbornInventoryMaterial>(), null);
            if (owner.Profile!.TargetKind != TimberbornBurnDamageTargetKind.Unknown ||
                !definitions[i].MatchesBody(old, Array.Empty<TimberbornInventoryDeclaration>()) || !observed.CanActivate(body))
                throw new ArgumentException("Brush upgrade requires the original inert obstacle.");
            candidates.Add((i, index));
        }
        if (candidates.Count == 0) return (history, damage);

        var bodies = candidates.Select(c => observed.RetainedBodies[c.Body]).ToArray();
        RequireInertSlots(bindings, simulation, bodies);
        var roles = candidates.Select(c => observed.InventoryDeclarations.Bodies[c.Body]).ToArray();
        var compiled = TimberbornOwnedMembershipPlan.CompileArrivals(observed.CurrentWorld, bodies, roles);
        var owners = history.Owners.ToArray();
        var witnesses = definitions.ToArray();
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < candidates.Count; i++)
        {
            int index = candidates[i].Owner;
            keys.Add(owners[index].TargetKey.StableId, compiled.Owners[i].TargetKey.StableId);
            owners[index] = compiled.Owners[i];
            witnesses[index] = compiled.Witnesses[i];
        }
        var rows = damage.BurnDamageStates.Select(row =>
        {
            if (!keys.TryGetValue(row.TargetKey, out string? key)) return row;
            if (row.DamageTaken != 0 || row.LastDamagedTick != 0)
                throw new ArgumentException("Cannot replace a damaged obstacle.");
            return row with { TargetKey = key };
        }).ToArray();
        return (new(owners, history.Natural, history.StorageCredits,
            OwnedNativeDefinitionSet.WithInventoryDeclarations(witnesses)), new(rows));
    }

    private static void RequireInertSlots(TimberbornMaterialBindingSnapshot bindings, FireSimSnapshot simulation,
        IEnumerable<TimberbornInitialMaterialBody> bodies)
    {
        var targets = new HashSet<uint>();
        foreach (var body in bodies)
        {
            var binding = NativeFieldOrder.Find(bindings.Entities, body.EntityId, static b => b.EntityId);
            if (binding is null || binding.Slots.Count != 1 || binding.Slots[0].MaterialGeneration != 0)
                throw new ArgumentException("Missing original brush slot.");
            targets.Add(binding.TargetId);
        }
        // Inspect the saved planes once, including hidden obstacles. A slot
        // never selected by the GPU has no material to verify.
        for (int i = 0; i < simulation.TargetIds.Length; i++)
            if (simulation.TargetIds[i] != 0 && targets.Contains(simulation.TargetIds[i]))
                RequireInert(simulation.Cells[i], simulation.CompanionFields[i]);
        foreach (var archive in simulation.MaterialAuthority.Archives)
            if (targets.Contains(archive.Identity.TargetId))
                RequireInert(archive.PackedCell, archive.Companion);
    }

    private static void RequireInert(uint cell, uint companion)
    {
        if ((cell & FireSimMaterialHandoffProtocol.PackedMaterialMask) != PackedCell.SetTerrain(0, 1) ||
            (companion & FireSimMaterialHandoffProtocol.CompanionMaterialMask) != WildfireMaterialFieldState.Unknown.Pack())
            throw new ArgumentException("Cannot replace previously combustible material with brush.");
    }
}
