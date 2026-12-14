using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

/// <summary>
/// Static checks belong to one exact pair of history and bindings. Only the guarded
/// lifecycle retains this index, using immutable snapshots published by the registry.
/// Activation, pending credit and damage still depend on the current step.
/// </summary>
internal sealed class OwnedHistoryAssociation
{
    private readonly TimberbornOwnedConsequenceSnapshot _history;
    private readonly TimberbornMaterialBindingSnapshot _bindings;
    private readonly HashSet<uint> _unownedTargets;
    private readonly List<FireSimMaterialIdentity> _creditSlots = new();
    private readonly Dictionary<string, OwnedConsequenceOwner> _retained;
    private readonly Dictionary<string, int> _damage = new(StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<Guid, OwnedConsequenceOwner> _owners;
    private Dictionary<Guid, OwnedNaturalProgress>? _natural;
    internal IReadOnlyList<Guid> Ids { get; }
    internal IReadOnlyDictionary<Guid, OwnedBodyRetention> Retention { get; }

    internal bool Matches(TimberbornOwnedConsequenceSnapshot history, TimberbornMaterialBindingSnapshot bindings) =>
        ReferenceEquals(_history, history) && ReferenceEquals(_bindings, bindings);

    internal OwnedHistoryAssociation(TimberbornOwnedConsequenceSnapshot history, TimberbornMaterialBindingSnapshot bindings)
    {
        _history = history;
        _bindings = bindings;
        var definitions = history.NativeDefinitions;
        var entities = bindings.Entities.ToDictionary(item => item.EntityId);
        var owners = history.Owners.ToDictionary(item => item.EntityId);
        _owners = owners;
        foreach (var binding in bindings.Entities.Where(binding => binding.Slots.Any(slot => slot.MaterialGeneration != 0)))
        {
            if (!owners.TryGetValue(binding.EntityId, out var owner) || owner.Family != NativeBurnTargetFamily.Tree ||
                definitions?.HasInventoryDeclarations != true ||
                definitions.Get(binding.EntityId).InventoryDeclarations is not { Count: 1 } declarations ||
                declarations[0].Role != TimberbornNativeInventoryRole.GoodStack ||
                binding.Slots.Count(slot => slot.MaterialGeneration != 0) != 1 ||
                binding.Slots.Any(slot => slot.MaterialGeneration != 0 &&
                    (slot.MaterialGeneration != TimberbornOwnedRemnantValidation.HarvestedStockGeneration || slot.LocalCoordinates.Z != 0)))
                throw new ArgumentException("Noninitial material generation requires exact harvested-tree ground-stock history.");
        }
        foreach (var credit in history.StorageCredits)
        {
            if (owners[credit.EntityId].Family != NativeBurnTargetFamily.Tree) continue;
            if (!entities.TryGetValue(credit.EntityId, out var tree) ||
                tree.Slots.SingleOrDefault(slot => slot.MaterialGeneration == TimberbornOwnedRemnantValidation.HarvestedStockGeneration) is not { } slot)
                throw new ArgumentException("Harvest stock credit requires a previously activated stock generation.");
            _creditSlots.Add(new(tree.TargetId, slot.SlotId));
        }
        if (definitions is not null)
            foreach (var witness in definitions.Definitions)
                if (!entities.TryGetValue(witness.EntityId, out var binding) ||
                    !SameFootprint(binding.Slots, witness.LocalFootprint))
                    throw new ArgumentException("Native definition footprint differs from its durable local slot bindings.");
        if (history.Owners.Any(owner => !entities.ContainsKey(owner.EntityId)))
            throw new ArgumentException("History has no retained native binding.");
        _unownedTargets = bindings.Entities.Where(entity => !owners.ContainsKey(entity.EntityId))
            .Select(entity => entity.TargetId).ToHashSet();
        _retained = history.Owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody)
            .ToDictionary(owner => owner.TargetKey.StableId);
        Ids = Array.AsReadOnly(history.Owners.Select(owner => owner.EntityId).ToArray());
        Retention = history.Owners.ToDictionary(owner => owner.EntityId, owner => owner.Retention);
    }

    internal static bool SameFootprint(IReadOnlyList<TimberbornMaterialSlotBinding> slots,
        IReadOnlyList<TimberbornCellCoordinates> footprint)
    {
        int i = 0;
        if (slots.Count == footprint.Count)
        {
            while (i < slots.Count && slots[i].LocalCoordinates == footprint[i]) i++;
            if (i == slots.Count) return true;
        }
        // The harvested stock generation shares its ground slot with the tree.
        // Bindings also need not be in canonical coordinate order.
        return slots.Select(slot => slot.LocalCoordinates).ToHashSet().SetEquals(footprint);
    }

    // The caller consumes this index synchronously, before the next validation.
    // Refill the damage table even when the immutable owner and progress rows match.
    internal HashSet<Guid> DetachedHarvests(TimberbornOwnedRestoreObservation observation) =>
        TimberbornOwnedRemnantValidation.CaptureDetachedHarvests(observation, _owners,
            _natural ??= _history.Natural.ToDictionary(item => item.EntityId), _damage);

    internal void Validate(FireSimSnapshot simulation, TimberbornConsequencePersistenceSnapshot damage)
    {
        var known = simulation.MaterialAuthority.KnownSlots;
        foreach (var slot in _creditSlots)
            if (!known.Contains(slot))
                throw new ArgumentException("Harvest stock credit requires a previously activated stock generation.");
        if (_unownedTargets.Count != 0 && known.Any(slot => _unownedTargets.Contains(slot.TargetId)))
            throw new ArgumentException("Known material origin has no canonical consequence history.");
        _damage.Clear();
        foreach (var entry in damage.BurnDamageStates)
            if (!_damage.TryAdd(entry.TargetKey, entry.DamageTaken) || !_retained.TryGetValue(entry.TargetKey, out var owner) || entry.DamageTaken < 0 ||
                entry.DamageTaken > owner.Profile!.Capacity || entry.LastDamagedTick > simulation.Tick)
                throw new ArgumentException("Complete body history has duplicate, extra, out-of-range, or future damage.");
        if (_damage.Count != _retained.Count) throw new ArgumentException("Complete body history is missing a retained owner's damage.");
    }
}
