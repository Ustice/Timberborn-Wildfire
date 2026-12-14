namespace Wildfire.Timberborn.Mapping;

/// <summary>One explicit native membership update; retained accounting and all historical witnesses stay authoritative.</summary>
internal sealed record TimberbornOwnedMembershipPlan(TimberbornOwnedConsequenceSnapshot History,
    TimberbornConsequencePersistenceSnapshot Consequences, IReadOnlyList<Guid> FreshEligibleOwners)
{
    internal static TimberbornOwnedMembershipPlan Build(TimberbornOwnedConsequenceSnapshot previous,
        TimberbornConsequencePersistenceSnapshot previousDamage, TimberbornOwnedLifecycleObservation observation)
    {
        var (changed, arrivals) = observation.FindMembershipChanges(previous);
        var definitions = previous.NativeDefinitions;
        if (definitions?.HasInventoryDeclarations != true)
            throw new NotSupportedException("Native membership updates require complete original definition evidence.");
        // Harvest, placement or stock changes can need a new registry without
        // changing membership. Staging still checks every definition and slot.
        var eligible = observation.Current.CaptureFreshEligibleOwners();
        if (!changed) return new(previous, previousDamage, eligible);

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
        var inventories = new TimberbornInventoryDeclarationCapture(roles);
        var initial = new TimberbornInitialWorldCapture(world.Grid, added, Array.Empty<TimberbornInitialExcludedEntity>(),
            Array.Empty<TimberbornInitialWaterSource>(), world.Environment, inventories);
        var compiled = TimberbornInitialBodyCompiler.Compile(initial, added.Select(TimberbornNativeInitialAccounting.Select));
        var newDamage = compiled.CreateDamage(world.Grid);
        var owners = previous.Owners.Select((owner, index) => owner.Retention == OwnedBodyRetention.RetainedBody &&
                observation.PresenceAt(index, owner.EntityId) == TimberbornOwnedBodyPresence.Absent
                    ? new OwnedConsequenceOwner(owner.EntityId, owner.Family, OwnedBodyRetention.RetiredNativeOwner, null) : owner)
            .Concat(added.Select(body => new OwnedConsequenceOwner(body.EntityId, body.Family!.Value, OwnedBodyRetention.RetainedBody,
                newDamage.CaptureOwnedProfile(new(TimberbornBurnDamageIdentity.ForEntity(body.EntityId, body.Family.Value)))))).ToArray();
        var natural = previous.Natural.Concat(added.Where(body => body.Family is NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop)
            .Select(body => new OwnedNaturalProgress(body.EntityId, 0, false, false, false, OwnedCharredPresentation.None)));
        var witnesses = added.Length == 0 ? definitions : OwnedNativeDefinitionSet.WithInventoryDeclarations(definitions.Definitions.Concat(added.Select(body =>
            OwnedNativeDefinitionWitness.Capture(body, inventories.Get(body.EntityId)))));
        var history = new TimberbornOwnedConsequenceSnapshot(owners, natural, previous.StorageCredits, witnesses);
        var retainedKeys = owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody).Select(owner => owner.TargetKey.StableId).ToHashSet();
        var damage = new TimberbornConsequencePersistenceSnapshot(previousDamage.BurnDamageStates.Where(entry => retainedKeys.Contains(entry.TargetKey))
            .Concat(TimberbornWildfirePersistenceCodec.CaptureConsequences(newDamage).BurnDamageStates).OrderBy(entry => entry.TargetKey, StringComparer.Ordinal).ToArray());
        return new(history, damage, eligible);
    }
}
