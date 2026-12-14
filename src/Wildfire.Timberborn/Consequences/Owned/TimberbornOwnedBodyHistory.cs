using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService
{
    private readonly ConditionalWeakTable<RegisteredTarget, OwnedBodyAccountingProfile> _ownedProfiles = new();

    internal OwnedBodyAccountingProfile CaptureOwnedProfile(TimberbornBurnDamageTargetKey key)
    {
        var state = _states[key];
        var registration = _registrations[key];
        // Owned registrations use a private descriptor compiled from a sealed
        // profile. Only the damage totals and location can vary between reads.
        if (registration.VerifiedProfile is { } verified && MatchesVerifiedState(verified, state))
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
        int index = 0;
        var restored = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog(Array.Empty<TimberbornBurnDamageDescriptor>()));
        var targets = new Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget>(facts.Count);
        var states = new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>(facts.Count);
        var templates = new Dictionary<string, OwnedDamageTemplate>(StringComparer.Ordinal);
        foreach (var owner in history.Owners)
        {
            if (owner.Retention != OwnedBodyRetention.RetainedBody) continue;
            if (index == facts.Count) throw MissingFact();
            var body = facts[index];
            if (body.EntityId != owner.EntityId)
            {
                // Independent restores may supply unordered evidence.
                byId ??= facts.ToDictionary(f => f.EntityId);
                if (!byId.TryGetValue(owner.EntityId, out body)) throw MissingFact();
            }
            var declarations = aligned ? inventories!.Bodies[index].Declarations : inventories?.Get(body.EntityId);
            index++;
            var profile = owner.Profile!;
            if (body.SpecId != profile.SpecId || body.Family != owner.Family ||
                body.PhysicalBodyKind != profile.TargetKind || !definitions.Get(owner.EntityId).MatchesBody(body, declarations))
                throw new ArgumentException("A required native body's static definition differs from its saved witness.");
#if WILDFIRE_VERIFY_PROJECTION
            var observed = inventories is null ? OwnedNativeDefinitionWitness.Capture(body) :
                OwnedNativeDefinitionWitness.Capture(body, inventories.Get(body.EntityId));
            if (!definitions.Get(owner.EntityId).Matches(observed))
                throw new InvalidOperationException("Direct native definition comparison disagrees with a fresh witness.");
#endif
            var key = owner.TargetKey;
            int? mortality = body.Shape == TimberbornInitialBodyShape.Tree && body.BodyProfile.IsBurnable
                ? body.BodyProfile.DamageCapacity : null;
            if (previous is not null && previous._grid == grid &&
                previous._registrations.TryGetValue(key, out var prior) &&
                prior is { IsActive: true, DuplicateCellCount: 0, OwnershipPriority: 0, UndamagedState: { } baseline } &&
                prior.TreeMortalityThreshold == mortality && ReferenceEquals(prior.VerifiedProfile, profile) &&
                SamePlacement(baseline, body))
            {
                // Only the private, immutable zero-damage state is shared. Apply the
                // new ledger below even when the previous service is already damaged.
                states.Add(key, baseline);
                targets.Add(key, prior);
            }
            else
            {
                // The same species can have different yields. Never reuse on name alone.
                if (!templates.TryGetValue(profile.SpecId, out var template) || !template.Profile.Matches(profile))
                    templates[profile.SpecId] = template = restored.CompileDamageTemplate(profile);
                var state = template.CreateState(grid, body, owner);
                states.Add(key, state);
                targets.Add(key, new(0, true, false, 0, template.Descriptor, mortality, profile, state));
            }
#if WILDFIRE_VERIFY_PROJECTION
            restored.VerifyOwnedDamage(grid, body, owner, states[key], targets[key]);
#endif
        }
        if (index != facts.Count) throw MissingFact();
        restored.PublishRegistration(grid, targets, states, Array.Empty<TimberbornBurnDamageTargetKey>(), reset: true);
        restored.RestoreOwnedBodyHistory(damage);
        return restored;

        static ArgumentException MissingFact() => new("Restore requires exactly one current fact record for each retained native owner.");
    }

    private static bool SamePlacement(TimberbornBurnDamageTargetState state, TimberbornInitialMaterialBody body)
    {
        var cells = state.OwnedCellIndices;
        if (body.Footprint.Count != cells.Count) return false;
        // Rotations can reorder cells. A mismatch safely selects full reconstruction.
        for (int i = 0; i < cells.Count; i++)
            if (body.Footprint[i].CellIndex != cells[i]) return false;
        return true;
    }

    private void RestoreOwnedBodyHistory(TimberbornConsequencePersistenceSnapshot damage)
    {
        // Whole-envelope validation has already checked exact membership/ranges; no legacy clamping.
        foreach (var entry in damage.BurnDamageStates)
        {
            var key = new TimberbornBurnDamageTargetKey(entry.TargetKey);
            var current = _states[key];
            if (current.DamageTaken == entry.DamageTaken && current.LastDamagedTick == entry.LastDamagedTick) continue;
            _states[key] = current with
            {
                DamageTaken = entry.DamageTaken,
                LastDamagedTick = entry.LastDamagedTick
            };
        }
    }
}
