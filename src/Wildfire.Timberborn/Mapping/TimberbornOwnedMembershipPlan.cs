namespace Wildfire.Timberborn.Mapping;

/// <summary>One explicit native membership update; retained accounting and all historical witnesses stay authoritative.</summary>
internal sealed record TimberbornOwnedMembershipPlan(TimberbornOwnedConsequenceSnapshot History,
    TimberbornConsequencePersistenceSnapshot Consequences)
{
    internal static TimberbornOwnedMembershipPlan Build(TimberbornOwnedConsequenceSnapshot previous,
        TimberbornConsequencePersistenceSnapshot previousDamage, TimberbornOwnedLifecycleObservation observation)
    {
        bool sameOwners = observation.ValidateMembership(previous, allowMembershipChanges: true);
        var definitions = previous.NativeDefinitions;
        if (definitions?.HasInventoryDeclarations != true)
            throw new NotSupportedException("Native membership updates require complete original definition evidence.");
        // Harvest, placement or stock changes can need a new registry without
        // changing membership. Staging still checks every definition and slot.
        if (sameOwners)
        {
            observation.Current.RequireSupportedCurrentWorld();
            return new(previous, previousDamage);
        }
        var world = observation.Current.CurrentWorld;
        var existing = previous.Owners.Select(owner => owner.EntityId).ToHashSet();
        var added = world.Bodies.Where(body => !existing.Contains(body.EntityId)).ToArray();
        var eligible = observation.Current.CaptureFreshEligibleOwners().ToHashSet();
        if (added.Any(body => !eligible.Contains(body.EntityId)))
            throw new NotSupportedException("New native material lacks current first-activation evidence.");
        var newIds = added.Select(body => body.EntityId).ToHashSet();
        var inventories = new TimberbornInventoryDeclarationCapture(world.InventoryDeclarations!.Bodies.Where(body => newIds.Contains(body.EntityId)));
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
        var witnesses = OwnedNativeDefinitionSet.WithInventoryDeclarations(definitions.Definitions.Concat(added.Select(body =>
            OwnedNativeDefinitionWitness.Capture(body, inventories.Get(body.EntityId)))));
        var history = new TimberbornOwnedConsequenceSnapshot(owners, natural, previous.StorageCredits, witnesses);
        var retainedKeys = owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody).Select(owner => owner.TargetKey.StableId).ToHashSet();
        var damage = new TimberbornConsequencePersistenceSnapshot(previousDamage.BurnDamageStates.Where(entry => retainedKeys.Contains(entry.TargetKey))
            .Concat(TimberbornWildfirePersistenceCodec.CaptureConsequences(newDamage).BurnDamageStates).OrderBy(entry => entry.TargetKey, StringComparer.Ordinal).ToArray());
        return new(history, damage);
    }
}
