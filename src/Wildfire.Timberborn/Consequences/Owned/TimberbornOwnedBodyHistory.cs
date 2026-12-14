using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService
{
    private readonly ConditionalWeakTable<RegisteredTarget, OwnedBodyAccountingProfile> _ownedProfiles = new();

    internal OwnedBodyAccountingProfile CaptureOwnedProfile(TimberbornBurnDamageTargetKey key)
    {
        var state = _states[key];
        var registration = _registrations[key];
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

    internal static TimberbornBurnDamageService CreateFromSavedOwnedDefinitions(Wildfire.Core.FireGrid grid,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage,
        IReadOnlyList<TimberbornInitialMaterialBody> facts)
        => CreateFromObservedDefinitions(grid, history, damage, facts, null);

    internal static TimberbornBurnDamageService CreateFromCompleteSavedOwnedDefinitions(Wildfire.Core.FireGrid grid,
        TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage,
        IReadOnlyList<TimberbornInitialMaterialBody> facts, TimberbornInventoryDeclarationCapture inventories)
    {
        inventories.RequireOwners(facts.Select(body => body.EntityId));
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
            states.Add(key, template.CreateState(grid, body, key));
            int? mortality = body.Shape == TimberbornInitialBodyShape.Tree && body.BodyProfile.IsBurnable
                ? body.BodyProfile.DamageCapacity : null;
            targets.Add(key, new(0, true, false, 0, template.Descriptor, mortality));
#if WILDFIRE_VERIFY_PROJECTION
            restored.VerifyOwnedDamage(grid, body, owner, states[key], targets[key]);
#endif
        }
        restored.PublishRegistration(grid, targets, states, Array.Empty<TimberbornBurnDamageTargetKey>(), reset: true);
        restored.RestoreOwnedBodyHistory(history, damage);
        return restored;
    }

    private void RestoreOwnedBodyHistory(TimberbornOwnedConsequenceSnapshot history, TimberbornConsequencePersistenceSnapshot damage)
    {
        var retained = history.Owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody).ToArray();
        if (_states.Count != retained.Length)
            throw new ArgumentException("Restored native body count differs from the complete saved accounting profile.");
        foreach (var owner in retained)
        {
            if (!_registrations.TryGetValue(owner.TargetKey, out var target))
                throw new ArgumentException("Missing restored native body registration.");
            // Fresh registrations have no cache yet. Try the immutable saved profile
            // against every live field before paying to sort and copy its collections.
            // A different native ordering still goes through canonical reconstruction.
            var expected = owner.Profile!;
            _ownedProfiles.Add(target, expected);
            var actual = CaptureOwnedProfile(owner.TargetKey);
            if (!ReferenceEquals(expected, actual) && !expected.Matches(actual))
                throw new ArgumentException("Restored native body definition differs from the complete saved accounting profile.");
        }
        // Whole-envelope validation has already checked exact membership/ranges; no legacy clamping.
        foreach (var entry in damage.BurnDamageStates)
        {
            var key = new TimberbornBurnDamageTargetKey(entry.TargetKey);
            _states[key] = _states[key] with
            {
                DamageTaken = entry.DamageTaken,
                LastDamagedTick = entry.LastDamagedTick
            };
        }
    }
}
