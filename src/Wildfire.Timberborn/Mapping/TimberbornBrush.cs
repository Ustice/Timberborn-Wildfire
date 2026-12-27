using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

// The original unknown obstacle remains an inert slot in upgraded saves.
// Generation one is reserved for stock left after a tree is harvested.
internal static class TimberbornBrush
{
    internal const uint Generation = 2;
    private static readonly WildfireMaterialFieldProfile Field =
        WildfireMaterialFieldSchema.Default.Lookup(WildfireMaterialClass.Brush);

    internal static readonly TimberbornBurnableProfile Profile = new(
        "Thorns", "brush", Field.Fuel, Field.BurnCapacity, Field.Flammability, false, false, true);

    internal static TimberbornBurnableProfile ReadProfile(TimberbornInitialMaterialBody body)
    {
        if (!TimberbornMaterialName.MatchesTemplate(body.SpecId, Profile.SpecId) ||
            body.Footprint.Count != 1 || body.Footprint[0].LocalCoordinates != default ||
            body.Yields.Count != 0 || body.Inventories.Count != 0 || body.ConstructionResources is not null)
            throw new NotSupportedException("Brush requires a single native Thorns obstacle without goods or construction.");
        return Profile;
    }

    internal static void RequireBinding(OwnedNativeDefinitionWitness? saved, IReadOnlyList<TimberbornMaterialSlotBinding> slots)
    {
        if (saved is not { Shape: TimberbornInitialBodyShape.Brush, InventoryDeclarations.Count: 0, Yields.Count: 0 } ||
            !TimberbornMaterialName.MatchesTemplate(saved.SpecId, Profile.SpecId) || saved.BodyProfile != Profile ||
            saved.LocalFootprint.Count != 1 || saved.LocalFootprint[0] != default ||
            slots.Count is < 1 or > 2 || slots.Count(s => s.MaterialGeneration == Generation) != 1 ||
            slots.Any(s => s.MaterialGeneration is not (0 or Generation)))
            throw new ArgumentException("Brush requires its own material slot and at most one inert predecessor.");
    }

    // A fully damaged body can trigger native removal after load. Require
    // the original GPU slot to corroborate each saved loss before staging.
    internal static void RequireSavedDamage(FireSimSnapshot field, TimberbornMaterialBindingSnapshot bindings,
        TimberbornConsequencePersistenceSnapshot damage)
    {
        Dictionary<uint, (uint Slot, int Remaining)>? expected = null;
        foreach (var row in damage.BurnDamageStates)
        {
            if (row.DamageTaken == 0 ||
                !TimberbornBurnDamageIdentity.TryGetEntity(row.TargetKey, NativeBurnTargetFamily.Brush, out var id)) continue;
            var binding = NativeFieldOrder.Find(bindings.Entities, id, static b => b.EntityId)!;
            var slot = binding.Slots.Single(s => s.MaterialGeneration == Generation);
            (expected ??= new()).Add(binding.TargetId, (slot.SlotId, Profile.FuelValue - row.DamageTaken));
        }
        if (expected is null) return;
        foreach (var archived in field.MaterialAuthority.Archives)
            Check(archived.Identity.TargetId, archived.Identity.SlotId, archived.PackedCell, archived.Companion);
        for (int i = 0; i < field.TargetIds.Length && expected.Count > 0; i++)
            if (field.TargetIds[i] != 0) Check(field.TargetIds[i], field.SlotIds[i], field.Cells[i], field.CompanionFields[i]);
        if (expected.Count != 0) throw new ArgumentException("Saved brush damage has no active or archived material.");

        void Check(uint target, uint slot, uint cell, uint companion)
        {
            if (!expected.TryGetValue(target, out var saved) || saved.Slot != slot) return;
            if (WildfireMaterialFieldState.Unpack(companion).MaterialClass != WildfireMaterialClass.Brush ||
                PackedCell.Fuel((ushort)cell) != saved.Remaining)
                throw new ArgumentException("Saved brush damage differs from remaining fuel.");
            expected.Remove(target);
        }
    }
}
