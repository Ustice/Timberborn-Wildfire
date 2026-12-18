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
        var definitions = previous.NativeDefinitions;
        if (definitions?.HasInventoryDeclarations != true)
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
        var inventories = new TimberbornInventoryDeclarationCapture(roles);
        var initial = new TimberbornInitialWorldCapture(world.Grid, added, Array.Empty<TimberbornInitialExcludedEntity>(),
            Array.Empty<TimberbornInitialWaterSource>(), world.Environment, inventories);
        var compiled = TimberbornInitialBodyCompiler.Compile(initial, added.Select(TimberbornNativeInitialAccounting.Select));
        var newDamage = compiled.CreateDamage(world.Grid);
        var retired = new HashSet<string>(StringComparer.Ordinal);
        if (!changes.HasRetirements && added.Length == 1)
        {
            var historyWithArrival = new TimberbornOwnedConsequenceSnapshot(previous,
                NewOwner(added[0]), Witness(added[0]));
            return new(historyWithArrival, UpdateDamage(previousDamage, newDamage, retired), eligible);
        }

        var owners = new OwnedConsequenceOwner[previous.Owners.Count + added.Length];
        for (int i = 0; i < previous.Owners.Count; i++)
        {
            var owner = previous.Owners[i];
            if (owner.Retention == OwnedBodyRetention.RetainedBody &&
                observation.PresenceAt(i, owner.EntityId) == TimberbornOwnedBodyPresence.Absent)
            {
                retired.Add(owner.TargetKey.StableId);
                owner = new(owner.EntityId, owner.Family, OwnedBodyRetention.RetiredNativeOwner, null);
            }
            owners[i] = owner;
        }
        for (int i = 0; i < added.Length; i++)
            owners[previous.Owners.Count + i] = NewOwner(added[i]);
        var natural = previous.Natural.Concat(added.Where(body => body.Family is NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop)
            .Select(body => new OwnedNaturalProgress(body.EntityId, 0, false, false, false, OwnedCharredPresentation.None)));
        var witnesses = added.Length == 0 ? definitions : OwnedNativeDefinitionSet.WithInventoryDeclarations(
            definitions.Definitions.Concat(added.Select(Witness)));
        var history = new TimberbornOwnedConsequenceSnapshot(owners, natural, previous.StorageCredits, witnesses);
        var damage = UpdateDamage(previousDamage, newDamage, retired);
        return new(history, damage, eligible);

        OwnedConsequenceOwner NewOwner(TimberbornInitialMaterialBody body)
        {
            var family = body.Family!.Value;
            var profile = newDamage.CaptureOwnedProfile(new(TimberbornBurnDamageIdentity.ForEntity(body.EntityId, family)));
            return new(body.EntityId, family, OwnedBodyRetention.RetainedBody, profile);
        }

        OwnedNativeDefinitionWitness Witness(TimberbornInitialMaterialBody body) =>
            OwnedNativeDefinitionWitness.Capture(body, inventories.Get(body.EntityId));
    }

    private static TimberbornConsequencePersistenceSnapshot UpdateDamage(
        TimberbornConsequencePersistenceSnapshot previousDamage, TimberbornBurnDamageService newDamage,
        HashSet<string> retired)
    {
        // Association already verified exact damage membership. Only retirements
        // lose their rows. Staging looks up keys and the save codec orders them.
        var prior = previousDamage.BurnDamageStates;
        var fresh = TimberbornWildfirePersistenceCodec.CaptureConsequences(newDamage).BurnDamageStates;
        var rows = new List<TimberbornBurnDamagePersistenceEntry>(prior.Count + fresh.Count);
        if (retired.Count == 0) rows.AddRange(prior);
        else
            foreach (var entry in prior)
                if (!retired.Contains(entry.TargetKey)) rows.Add(entry);
        if (rows.Count != prior.Count - retired.Count)
            throw new ArgumentException("Each retiring native owner requires its damage record.");
        rows.AddRange(fresh);
        return new(rows.AsReadOnly());
    }
}
