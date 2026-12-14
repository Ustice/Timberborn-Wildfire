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
        => CreateFromObservedDefinitions(grid, history, damage, facts, null);

    internal static TimberbornBurnDamageService CreateFromCompleteSavedOwnedDefinitions(Wildfire.Core.FireGrid grid,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage,
        IReadOnlyList<TimberbornInitialMaterialBody> facts, TimberbornInventoryDeclarationCapture inventories)
    {
        inventories.RequireOwners(facts);
        return CreateFromObservedDefinitions(grid, history, damage, facts, inventories);
    }

    private static TimberbornBurnDamageService CreateFromObservedDefinitions(Wildfire.Core.FireGrid grid,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage,
        IReadOnlyList<TimberbornInitialMaterialBody> facts, TimberbornInventoryDeclarationCapture? inventories)
    {
        var definitions = history.NativeDefinitions ?? throw new NotSupportedException("Saved native definition evidence is unavailable.");
        var retained = history.Owners.Where(o => o.Retention == OwnedBodyRetention.RetainedBody).ToArray();
        if (facts.Count != retained.Length)
            throw new ArgumentException("Restore requires exactly one current fact record for each retained native owner.");
        var byId = facts.ToDictionary(f => f.EntityId);
        var restored = new TimberbornBurnDamageService(new TimberbornBurnDamageDescriptorCatalog(Array.Empty<TimberbornBurnDamageDescriptor>()));
        var targets = new Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget>(retained.Length);
        var states = new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>(retained.Length);
        var templates = new Dictionary<string, OwnedDamageTemplate>(StringComparer.Ordinal);
        foreach (var owner in retained)
        {
            var profile = owner.Profile!;
            if (!byId.TryGetValue(owner.EntityId, out var body) || body.SpecId != profile.SpecId || body.Family != owner.Family ||
                body.PhysicalBodyKind != profile.TargetKind || !definitions.Get(owner.EntityId).MatchesBody(body, inventories?.Get(body.EntityId)))
                throw new ArgumentException("A required native body's static definition differs from its saved witness.");
#if WILDFIRE_VERIFY_PROJECTION
            var observed = inventories is null ? OwnedNativeDefinitionWitness.Capture(body) :
                OwnedNativeDefinitionWitness.Capture(body, inventories.Get(body.EntityId));
            if (!definitions.Get(owner.EntityId).Matches(observed))
                throw new InvalidOperationException("Direct native definition comparison disagrees with a fresh witness.");
#endif
            // The same species can have different yields. Never reuse on name alone.
            if (!templates.TryGetValue(profile.SpecId, out var template) || !template.Profile.Matches(profile))
                templates[profile.SpecId] = template = restored.CompileDamageTemplate(profile);
            var key = owner.TargetKey;
            states.Add(key, template.CreateState(grid, body, owner));
            int? mortality = body.Shape == TimberbornInitialBodyShape.Tree && body.BodyProfile.IsBurnable
                ? body.BodyProfile.DamageCapacity : null;
            targets.Add(key, new(0, true, false, 0, template.Descriptor, mortality, profile));
#if WILDFIRE_VERIFY_PROJECTION
            restored.VerifyOwnedDamage(grid, body, owner, states[key], targets[key]);
#endif
        }
        restored.PublishRegistration(grid, targets, states, Array.Empty<TimberbornBurnDamageTargetKey>(), reset: true);
        restored.RestoreOwnedBodyHistory(damage);
        return restored;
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
