using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService
{
    // Lives only for one rebuild. Recompute from the resource catalog, never
    // trust saved capacity as evidence that a definition is still compatible.
    private OwnedDamageTemplate CompileDamageTemplate(OwnedBodyAccountingProfile profile)
    {
        var descriptor = new TimberbornBurnDamageDescriptor(profile.SpecId, profile.TargetKind, profile.MaterialKind,
            profile.ResourceYields, profile.ConstructionResources, profile.BurnableProfile);
        var capacity = _capacityCalculator.Calculate(descriptor);
        // Validate once per distinct accounting definition. A save can claim a
        // different fuel value or capacity even if its native shape matches.
        var actual = new OwnedBodyAccountingProfile(descriptor.SpecId, descriptor.TargetKind, descriptor.MaterialKind,
            capacity.Capacity, capacity.FuelValue, capacity.Flammability, capacity.MissingResourceIds,
            capacity.AccountedResourceIds, descriptor.BurnableProfile, descriptor.ResourceYields, descriptor.ConstructionResources);
        if (!profile.Matches(actual))
            throw new ArgumentException("Restored native body definition differs from the complete saved accounting profile.");
        bool sameOrder = capacity.MissingResourceIds.SequenceEqual(profile.MissingResources) &&
            capacity.AccountedResourceIds.SequenceEqual(profile.AccountedResources);
        return new(profile, descriptor, capacity, sameOrder);
    }

    private sealed record OwnedDamageTemplate(OwnedBodyAccountingProfile Profile,
        TimberbornBurnDamageDescriptor Descriptor, TimberbornBurnDamageCapacity Capacity, bool SameOrder)
    {
        internal TimberbornBurnDamageTargetState CreateState(FireGrid grid, TimberbornInitialMaterialBody body,
            OwnedConsequenceOwner owner)
        {
            // A captured footprint is already nonempty and bijective. It is
            // ordered by local coordinates, which can rotate in world space.
            var cells = new int[body.Footprint.Count];
            for (int i = 0; i < cells.Length; i++)
            {
                int index = body.Footprint[i].CellIndex;
                if ((uint)index >= (uint)grid.CellCount) throw new ArgumentOutOfRangeException(nameof(body));
                cells[i] = index;
            }
            if (cells.Length > 1) Array.Sort(cells);
            var profile = owner.Profile!;
            return new(owner.TargetKey, Descriptor.SpecId, Descriptor.TargetKind, Descriptor.MaterialKind,
                Capacity.Capacity, Capacity.FuelValue, Capacity.Flammability, 0, 0, Array.AsReadOnly(cells),
                SameOrder ? profile.MissingResources : Array.AsReadOnly(Capacity.MissingResourceIds.ToArray()),
                SameOrder ? profile.AccountedResources : Array.AsReadOnly(Capacity.AccountedResourceIds.ToArray()));
        }
    }

#if WILDFIRE_VERIFY_PROJECTION
    // Check the direct footprint and grouped capacity against the ordinary
    // registration path before applying saved damage to any owner.
    private void VerifyOwnedDamage(FireGrid grid, TimberbornInitialMaterialBody body, OwnedConsequenceOwner owner,
        TimberbornBurnDamageTargetState state, RegisteredTarget registration)
    {
        var p = owner.Profile!;
        var descriptor = new TimberbornBurnDamageDescriptor(p.SpecId, p.TargetKind, p.MaterialKind,
            p.ResourceYields, p.ConstructionResources, p.BurnableProfile);
        var target = TimberbornBurnDamageTargetRegistration.FromBody(grid, body, owner.TargetKey, descriptor);
        var expected = BuildState(grid, target, _dynamicDescriptorsBySpecId);
        var other = expected.State;
        if (state with { OwnedCellIndices = other.OwnedCellIndices, MissingResourceIds = other.MissingResourceIds,
                AccountedResourceIds = other.AccountedResourceIds } != other ||
            !state.OwnedCellIndices.SequenceEqual(other.OwnedCellIndices) ||
            !state.MissingResourceIds.SequenceEqual(other.MissingResourceIds) ||
            !state.AccountedResourceIds.SequenceEqual(other.AccountedResourceIds) ||
            registration with { Descriptor = descriptor, VerifiedProfile = null, UndamagedState = null } != CreateRegistration(target, expected))
            throw new InvalidOperationException("Grouped damage state differs from individual registration.");
    }
#endif
}
