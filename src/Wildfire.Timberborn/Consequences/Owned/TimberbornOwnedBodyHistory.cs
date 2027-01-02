using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService
{
    // Only a complete rebuild can prove this association. Updating damage
    // and last-hit ticks preserves the profile. Registration replaces the map.
    private IReadOnlyList<OwnedConsequenceOwner>? _restoredOwners;
    internal bool HasRestoredAccounting(IReadOnlyList<OwnedConsequenceOwner> owners) =>
        ReferenceEquals(owners, _restoredOwners);

    private readonly ConditionalWeakTable<RegisteredTarget, OwnedBodyAccountingProfile> _ownedProfiles = new();

    internal OwnedBodyAccountingProfile CaptureOwnedProfile(TimberbornBurnDamageTargetKey key)
    {
        var state = _states[key];
        var registration = _registrations[key];
        // Owned registrations use a private descriptor compiled from a sealed
        // profile. Only the damage totals and location can vary between reads.
        if (registration.Verified?.Profile is { } verified && MatchesVerifiedState(verified, state))
            return verified;
        var descriptor = registration.Descriptor;
        // State and descriptor collections remain publicly readable. Recheck their
        // actual values; reference identity alone must not hide a changed definition.
        if (_ownedProfiles.TryGetValue(registration, out var profile) &&
            profile.SpecId == state.SpecId && profile.TargetKind == state.TargetKind && profile.MaterialKind == state.MaterialKind &&
            profile.Capacity == state.DamageCapacity && profile.FuelValue == state.FuelValue && profile.Flammability == state.Flammability &&
            profile.BurnableProfile == descriptor.BurnableProfile && profile.MissingResources.SequenceEqual(state.MissingResourceIds) &&
            profile.AccountedResources.SequenceEqual(state.AccountedResourceIds) && profile.ResourceYields.SequenceEqual(descriptor.ResourceYields) &&
            profile.ConstructionResources.SequenceEqual(descriptor.ConstructionResources)) return profile;
        profile = new(state.SpecId, state.TargetKind, state.MaterialKind, state.DamageCapacity, state.FuelValue,
            state.Flammability, state.MissingResourceIds, state.AccountedResourceIds, descriptor.BurnableProfile,
            descriptor.ResourceYields, descriptor.ConstructionResources);
        _ownedProfiles.Remove(registration);
        _ownedProfiles.Add(registration, profile);
        return profile;
    }

    private static bool MatchesVerifiedState(OwnedBodyAccountingProfile profile, TimberbornBurnDamageTargetState state) =>
        profile.SpecId == state.SpecId && profile.TargetKind == state.TargetKind && profile.MaterialKind == state.MaterialKind &&
        profile.Capacity == state.DamageCapacity && profile.FuelValue == state.FuelValue && profile.Flammability == state.Flammability &&
        ReferenceEquals(profile.MissingResources, state.MissingResourceIds) &&
        ReferenceEquals(profile.AccountedResources, state.AccountedResourceIds);

    internal static TimberbornBurnDamageService CreateFromSavedOwnedDefinitions(Wildfire.Core.FireGrid grid,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage,
        IReadOnlyList<TimberbornInitialMaterialBody> facts)
        => CreateFromObservedDefinitions(grid, history, damage, facts, null, null);

    internal static TimberbornBurnDamageService CreateFromCompleteSavedOwnedDefinitions(Wildfire.Core.FireGrid grid,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage,
        IReadOnlyList<TimberbornInitialMaterialBody> facts, TimberbornInventoryDeclarationCapture inventories,
        TimberbornBurnDamageService? previous = null)
        => CreateFromObservedDefinitions(grid, history, damage, facts, inventories, previous);

    private static TimberbornBurnDamageService CreateFromObservedDefinitions(Wildfire.Core.FireGrid grid,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage,
        IReadOnlyList<TimberbornInitialMaterialBody> facts, TimberbornInventoryDeclarationCapture? inventories,
        TimberbornBurnDamageService? previous)
    {
        var definitions = history.NativeDefinitions ?? throw new NotSupportedException("Saved native definition evidence is unavailable.");
        bool aligned = inventories?.RequireOwners(facts) == true;
        Dictionary<Guid, TimberbornInitialMaterialBody>? byId = null;
        var rows = damage.BurnDamageStates;
        int orderedCount = Math.Min(facts.Count, rows.Count);
        int index = 0;
        var restored = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog(Array.Empty<TimberbornBurnDamageDescriptor>()));
        // Share immutable registrations, never mutable damage or hit events.
        // Writes below copy only the pages containing changed owners.
        var registrations = previous?._grid == grid ? previous._registrations : null;
        var targets = registrations ?? new(facts.Count);
        var states = new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>(facts.Count);
        var templates = new Dictionary<string, OwnedDamageTemplate>(StringComparer.Ordinal);
        bool exactProfiles = true;
        var owners = history.OwnerRows;
        var witnesses = definitions.Rows;
        var roles = aligned ? inventories!.Rows : default;
        for (int ownerIndex = 0; ownerIndex < owners.Length; ownerIndex++)
        {
            var owner = owners[ownerIndex];
            if (owner.Retention != OwnedBodyRetention.RetainedBody)
            {
                if (registrations?.ContainsKey(owner.TargetKey) == true)
                    WritableTargets().Remove(owner.TargetKey, out _);
                continue;
            }
            var body = FindBody(owner.EntityId, index);
            var declarations = aligned ? roles[index].Declarations : inventories?.Get(body.EntityId);
            // The immutable snapshot checked both sequences at construction.
            // Legacy witnesses omit retired owners, just like the live facts.
            var witness = witnesses[definitions.HasInventoryDeclarations ? ownerIndex : index];
            var profile = owner.Profile!;
            var key = owner.TargetKey;
            var prior = registrations is not null && registrations.TryGetValue(key, out var found) ? found : null;
            bool matched = prior?.Verified?.Matches(body, witness, declarations) == true;
            if (body.SpecId != profile.SpecId || body.Family != owner.Family ||
                body.PhysicalBodyKind != profile.TargetKind || !matched && !witness.MatchesBody(body, declarations))
                throw new ArgumentException("A required native body's static definition differs from its saved witness.");
#if WILDFIRE_VERIFY_PROJECTION
            var observed = inventories is null ? OwnedNativeDefinitionWitness.Capture(body) :
                OwnedNativeDefinitionWitness.Capture(body, inventories.Get(body.EntityId));
            if (!definitions.Get(owner.EntityId).Matches(observed))
                throw new InvalidOperationException("Direct native definition comparison disagrees with a fresh witness.");
#endif
            int? mortality = body.Shape == TimberbornInitialBodyShape.Tree && body.BodyProfile.IsBurnable
                ? body.BodyProfile.DamageCapacity : null;
            TimberbornBurnDamageTargetState pristine;
            if (prior is { IsActive: true, DuplicateCellCount: 0, OwnershipPriority: 0, Verified: { } verified } &&
                prior.TreeMortalityThreshold == mortality && ReferenceEquals(verified.Profile, profile) &&
                (matched || SamePlacement(verified.Body, body)))
            {
                pristine = verified.Undamaged;
            }
            else
            {
                // The same species can have different yields. Never reuse on name alone.
                if (!templates.TryGetValue(profile.SpecId, out var template) || !template.Profile.Matches(profile))
                    templates[profile.SpecId] = template = restored.CompileDamageTemplate(profile);
                pristine = template.CreateState(grid, body, owner);
                WritableTargets()[key] = new(0, true, false, 0, template.Descriptor, mortality,
                    new(profile, pristine, body, witness, declarations));
            }
#if WILDFIRE_VERIFY_PROJECTION
            restored.VerifyOwnedDamage(grid, body, owner, pristine, targets[key]);
#endif
            exactProfiles &= MatchesVerifiedState(profile, pristine);
            states.Add(key, ApplyLedgerRow(pristine, index));
            index++;
        }
        if (index != facts.Count) throw MissingFact();

        // Independent restores can omit prior identities without a retirement
        // witness. Every live key was checked above, so only extras can remain.
        if (registrations is not null && targets.Count != states.Count)
        {
            foreach (var pair in registrations)
                if (!states.ContainsKey(pair.Key)) WritableTargets().Remove(pair.Key, out _);
        }
        if (ReferenceEquals(targets, registrations))
            restored.UseUnchangedRegistration(previous!, states);
        else
            restored.UseVerifiedRegistration(grid, targets, states);
        restored.RestoreRemainingDamage(rows, orderedCount);
        if (exactProfiles) restored._restoredOwners = history.Owners;
        return restored;

        RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> WritableTargets()
        {
            if (ReferenceEquals(targets, registrations)) targets = new(targets);
            return targets;
        }

        TimberbornInitialMaterialBody FindBody(Guid id, int position)
        {
            if (position == facts.Count) throw MissingFact();
            var body = facts[position];
            if (body.EntityId == id) return body;
            // Independent restores can supply unordered facts.
            byId ??= facts.ToDictionary(f => f.EntityId);
            return byId.TryGetValue(id, out body) ? body : throw MissingFact();
        }

        TimberbornBurnDamageTargetState ApplyLedgerRow(TimberbornBurnDamageTargetState pristine, int position)
        {
            if (position >= orderedCount) return pristine;
            var row = rows[position];
            if (row.TargetKey == pristine.TargetKey.StableId) return WithDamage(pristine, row);
            // Apply this row and the rest by key after registration.
            orderedCount = position;
            return pristine;
        }

        static ArgumentException MissingFact() => new("Restore requires exactly one current fact record for each retained native owner.");
    }

    // A direct refresh keeps the same owners, placements and role declarations.
    // Check the changed rows against their original witnesses before borrowing
    // registrations. Each new consumer gets a private ledger and no hit events.
    internal TimberbornBurnDamageService? CopyForRefresh(TimberbornOwnedConsequenceSnapshot history,
        TimberbornOwnedRestoreObservation previous, TimberbornOwnedRestoreObservation current)
    {
        var next = current.CurrentWorld;
        if (!HasRestoredAccounting(history.Owners) || _grid != next.Grid ||
            history.NativeDefinitions is not { HasInventoryDeclarations: true } definitions ||
            !ReferenceEquals(previous.RetainedBodies, previous.CurrentWorld.Bodies) ||
            !ReferenceEquals(current.RetainedBodies, next.Bodies) ||
            !next.TryGetRefresh(previous.CurrentWorld, out var slots)) return null;

        foreach (int index in slots)
        {
            var body = next.BodyRows[index];
            if (!definitions.Get(body.EntityId).MatchesBody(body, current.InventoryDeclarations.Rows[index].Declarations))
                return null;
        }

        var copy = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog(Array.Empty<TimberbornBurnDamageDescriptor>()));
        copy.UseUnchangedRegistration(this, new(_states));
        copy._restoredOwners = history.Owners;
        return copy;
    }

    // These inputs are immutable copies, never live entities. A changed
    // declaration, including absent versus explicitly empty, needs a full check.
    private sealed record VerifiedDamageBody(OwnedBodyAccountingProfile Profile,
        TimberbornBurnDamageTargetState Undamaged, TimberbornInitialMaterialBody Body,
        OwnedNativeDefinitionWitness Witness, IReadOnlyList<TimberbornInventoryDeclaration>? Declarations)
    {
        internal bool Matches(TimberbornInitialMaterialBody body, OwnedNativeDefinitionWitness witness,
            IReadOnlyList<TimberbornInventoryDeclaration>? declarations) =>
            ReferenceEquals(Body, body) && ReferenceEquals(Witness, witness) &&
            (ReferenceEquals(Declarations, declarations) || Declarations?.Count == 0 && declarations?.Count == 0);
    }

    // Only called on a fresh service after matching every key, verified profile,
    // active registration and footprint. Registration changes publish new maps.
    // The mutable damage ledger and the last-hit events always remain private.
    private void UseUnchangedRegistration(TimberbornBurnDamageService previous,
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states)
    {
#if WILDFIRE_VERIFY_PROJECTION
        var expected = Summarize(previous._grid!.Value, states)
            .Index(previous._registrations, (key, _) => states[key].OwnedCellIndices);
        RequireSameCoverage(expected, previous._coverage.Value);
#endif
        _grid = previous._grid;
        _registrations = previous._registrations;
        _coverage = previous._coverage;
        ReplaceStates(states);
    }

    private static bool SamePlacement(TimberbornInitialMaterialBody previous, TimberbornInitialMaterialBody body)
    {
        // Compare two captures in local slot order. The damage state's world
        // indices are sorted numerically, which differs on rotated buildings.
        if (previous.Footprint.Count != body.Footprint.Count) return false;
        for (int i = 0; i < body.Footprint.Count; i++)
            if (previous.Footprint[i] != body.Footprint[i]) return false;
        return true;
    }

    // Independent saves can supply sparse or unordered rows. Apply the
    // remaining suffix in its original order, resolving each target by key.
    private void RestoreRemainingDamage(IReadOnlyList<TimberbornBurnDamagePersistenceEntry> rows, int start)
    {
        for (int i = start; i < rows.Count; i++)
        {
            var entry = rows[i];
            var current = _states[new TimberbornBurnDamageTargetKey(entry.TargetKey)];
            var updated = WithDamage(current, entry);
            if (!ReferenceEquals(current, updated)) UpdateState(updated);
        }
    }

    private static TimberbornBurnDamageTargetState WithDamage(TimberbornBurnDamageTargetState current,
        TimberbornBurnDamagePersistenceEntry entry) =>
        current.DamageTaken == entry.DamageTaken && current.LastDamagedTick == entry.LastDamagedTick
            ? current
            : current with { DamageTaken = entry.DamageTaken, LastDamagedTick = entry.LastDamagedTick };
}
