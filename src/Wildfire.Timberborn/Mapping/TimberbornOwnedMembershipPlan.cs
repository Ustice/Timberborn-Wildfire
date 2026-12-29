namespace Wildfire.Timberborn.Mapping;

/// <summary>One explicit native membership update; retained accounting and all historical witnesses stay authoritative.</summary>
internal sealed record TimberbornOwnedMembershipPlan(TimberbornOwnedConsequenceSnapshot History,
    TimberbornConsequencePersistenceSnapshot Consequences, IReadOnlyList<Guid> FreshEligibleOwners)
{
    internal static TimberbornOwnedMembershipPlan Build(TimberbornOwnedConsequenceSnapshot previous,
        TimberbornConsequencePersistenceSnapshot previousDamage, TimberbornOwnedLifecycleObservation observation)
    {
        var changes = observation.FindMembershipChanges(previous);
        var arrivals = changes.Arrivals;
        if (previous.NativeDefinitions?.HasInventoryDeclarations != true)
            throw new NotSupportedException("Native membership updates require complete original definition evidence.");
        // Harvest, placement or stock changes can need a new registry without
        // changing membership. Staging still checks every definition and slot.
        var eligible = observation.Current.CaptureFreshEligibleOwners();
        if (!changes.Changed) return new(previous, previousDamage, eligible);

        var world = observation.Current.CurrentWorld;
        var added = new TimberbornInitialMaterialBody[arrivals.Count];
        var roles = new TimberbornBodyInventoryDeclarations[arrivals.Count];
        // The supported world and its eligibility subset share Guid order.
        int permission = 0;
        for (int i = 0; i < arrivals.Count; i++)
        {
            int index = arrivals[i];
            var body = world.Bodies[index];
            while (permission < eligible.Count && eligible[permission].CompareTo(body.EntityId) < 0) permission++;
            if (permission == eligible.Count || eligible[permission] != body.EntityId)
                throw new NotSupportedException("New native material lacks current first-activation evidence.");
            added[i] = body;
            roles[i] = world.InventoryDeclarations!.Bodies[index];
        }
        var (owners, witnesses, newDamage) = CompileArrivals(world, added, roles);
        var history = new TimberbornOwnedConsequenceSnapshot(previous, owners, witnesses,
            changes.Retirements.Select(r => r.OwnerIndex).ToArray());
        var damage = TimberbornDamageReadings.ApplyMembership(previousDamage, newDamage, changes);
        return new(history, damage, eligible);
    }

    internal static (OwnedConsequenceOwner[] Owners, OwnedNativeDefinitionWitness[] Witnesses, TimberbornBurnDamageService Damage)
        CompileArrivals(TimberbornInitialWorldCapture world, TimberbornInitialMaterialBody[] added,
            TimberbornBodyInventoryDeclarations[] roles)
    {
        var inventories = new TimberbornInventoryDeclarationCapture(roles);
        var initial = new TimberbornInitialWorldCapture(world.Grid, added, Array.Empty<TimberbornInitialExcludedEntity>(),
            Array.Empty<TimberbornInitialWaterSource>(), world.Environment, inventories);
        var compiled = TimberbornInitialBodyCompiler.Compile(initial, added.Select(TimberbornNativeInitialAccounting.Select));
        var newDamage = compiled.CreateDamage(world.Grid);
        var owners = Array.ConvertAll(added, NewOwner);
        var witnesses = Array.ConvertAll(added, Witness);
        return (owners, witnesses, newDamage);

        OwnedConsequenceOwner NewOwner(TimberbornInitialMaterialBody body)
        {
            var family = body.Family!.Value;
            var profile = newDamage.CaptureOwnedProfile(new(TimberbornBurnDamageIdentity.ForEntity(body.EntityId, family)));
            return new(body.EntityId, family, OwnedBodyRetention.RetainedBody, profile);
        }

        OwnedNativeDefinitionWitness Witness(TimberbornInitialMaterialBody body) =>
            OwnedNativeDefinitionWitness.Capture(body, inventories.Get(body.EntityId));
    }
}
