using Timberborn.BlockingSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.FireSafety;

// A closure needs the exact building and blocker attached to this status.
// Only their links are reusable. Damage, heat, marker state and the token
// controlling access are all read again, even on a hit.
internal sealed record StructureClosureComponents(
    EntityComponent Entity, Building Building, BlockableObject Blockable,
    NativeComponentOwner Owner, NativeListSnapshot<object>.Stamp Components)
{
    internal static StructureClosureComponents? Capture(EntityComponent entity, Building building,
        BlockableObject blockable, OwnedStructureFireStatus status)
    {
        var owner = NativeComponentOwner.AtAdmission(entity, building);
        if (!owner.Owns(blockable) || !owner.Owns(status) ||
            !ReferenceEquals(entity.GetComponent<EntityComponent>(), entity)) return null;
        var components = NativeListSnapshot<object>.Revision(entity.AllComponents);
        return components.Available ? new(entity, building, blockable, owner, components) : null;
    }

    // The API has checked the registered entity's Unity object and lifecycle.
    // On the reviewed build all four components read GameObject from the
    // same cache. A changed list, cache or component requires fresh lookups.
    internal bool Matches(EntityComponent entity, OwnedStructureFireStatus status) =>
        ReferenceEquals(entity, Entity) && Components.Matches(NativeListSnapshot<object>.Revision(entity.AllComponents)) &&
        Owner.Owns(entity) && Owner.Owns(status) && Owner.Owns(Building) && Owner.Owns(Blockable);
}
