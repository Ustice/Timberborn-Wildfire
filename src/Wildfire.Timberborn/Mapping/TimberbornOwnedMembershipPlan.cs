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
        var inventories = new TimberbornInventoryDeclarationCapture(roles);
        var initial = new TimberbornInitialWorldCapture(world.Grid, added, Array.Empty<TimberbornInitialExcludedEntity>(),
            Array.Empty<TimberbornInitialWaterSource>(), world.Environment, inventories);
        var compiled = TimberbornInitialBodyCompiler.Compile(initial, added.Select(TimberbornNativeInitialAccounting.Select));
        var newDamage = compiled.CreateDamage(world.Grid);
        var owners = Array.ConvertAll(added, NewOwner);
        var witnesses = Array.ConvertAll(added, Witness);
        var history = new TimberbornOwnedConsequenceSnapshot(previous, owners, witnesses, changes.Retirements);
        var retired = new HashSet<string>(changes.Retirements.Select(i => previous.Owners[i].TargetKey.StableId), StringComparer.Ordinal);
        var damage = UpdateDamage(previousDamage, newDamage, retired, history);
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
        HashSet<string> retired, TimberbornOwnedConsequenceSnapshot history)
    {
        var prior = previousDamage.BurnDamageStates;
        var fresh = TimberbornWildfirePersistenceCodec.CaptureConsequences(newDamage).BurnDamageStates;
        var rows = new List<TimberbornBurnDamagePersistenceEntry>(prior.Count + fresh.Count);
        // Native registrations usually arrive in Guid order. Keep them in
        // that order so the next association can also walk them directly.
        int old = 0, added = 0;
        foreach (var owner in history.Owners)
        {
            string key = owner.TargetKey.StableId;
            if (owner.Retention == OwnedBodyRetention.RetiredNativeOwner)
            {
                if (old < prior.Count && prior[old].TargetKey == key && retired.Contains(key)) old++;
                continue;
            }
            if (old < prior.Count && prior[old].TargetKey == key) rows.Add(prior[old++]);
            else if (added < fresh.Count && fresh[added].TargetKey == key) rows.Add(fresh[added++]);
            else break;
        }
        if (old == prior.Count && added == fresh.Count && rows.Count == old + added - retired.Count)
            return new(rows.AsReadOnly());

        // Independent readers and saved games may supply another order.
        // Keep every surviving record intact and let staging check by key.
        rows.Clear();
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
