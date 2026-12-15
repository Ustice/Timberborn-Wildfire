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
    private readonly Dictionary<string, int> _retained;
    private readonly int[] _damage;
    internal IReadOnlyList<Guid> Ids { get; }
    internal IReadOnlyDictionary<Guid, OwnedBodyRetention> Retention { get; }

    internal bool Matches(TimberbornOwnedConsequenceSnapshot history, TimberbornMaterialBindingSnapshot bindings) =>
        ReferenceEquals(_history, history) && ReferenceEquals(_bindings, bindings);

    internal OwnedHistoryAssociation(TimberbornOwnedConsequenceSnapshot history, TimberbornMaterialBindingSnapshot bindings)
    {
        _history = history;
        _bindings = bindings;
        var definitions = history.NativeDefinitions;
        var entities = OrderedBindings(bindings.Entities);
        var ids = new Guid[history.Owners.Count];
        var retention = new Dictionary<Guid, OwnedBodyRetention>(ids.Length);
        _retained = new(ids.Length, StringComparer.Ordinal);
        _damage = new int[ids.Length];
        _unownedTargets = new();

        // Published bindings, history and witnesses have the same Guid order.
        // Legacy saves may also have unowned bindings or only retained witnesses.
        int index = 0, witnessIndex = 0;
        foreach (var binding in entities)
        {
            var owner = index < ids.Length ? history.Owners[index] : null;
            if (owner is null || binding.EntityId != owner.EntityId)
            {
                if (HasNewGeneration(binding.Slots))
                    throw new ArgumentException("An unowned binding cannot contain harvested stock.");
                _unownedTargets.Add(binding.TargetId);
                continue;
            }
            ids[index] = owner.EntityId;
            retention.Add(owner.EntityId, owner.Retention);
            if (owner.Retention == OwnedBodyRetention.RetainedBody)
                _retained.Add(owner.TargetKey.StableId, index);
            index++;

            if (definitions is not null && witnessIndex < definitions.Definitions.Count &&
                definitions.Definitions[witnessIndex].EntityId == binding.EntityId)
            {
                var witness = definitions.Definitions[witnessIndex++];
                if (!SameFootprint(binding.Slots, witness.LocalFootprint))
                    throw new ArgumentException("Native definition footprint differs from its durable local slot bindings.");
            }
            if (!HasNewGeneration(binding.Slots)) continue;
            if (owner.Family != NativeBurnTargetFamily.Tree ||
                definitions?.HasInventoryDeclarations != true ||
                definitions.Get(binding.EntityId).InventoryDeclarations is not { Count: 1 } declarations ||
                declarations[0].Role != TimberbornNativeInventoryRole.GoodStack ||
                binding.Slots.Count(slot => slot.MaterialGeneration != 0) != 1 ||
                binding.Slots.Any(slot => slot.MaterialGeneration != 0 &&
                    (slot.MaterialGeneration != TimberbornOwnedRemnantValidation.HarvestedStockGeneration || slot.LocalCoordinates.Z != 0)))
                throw new ArgumentException("Noninitial material generation requires exact harvested-tree ground-stock history.");
        }
        if (index != ids.Length || witnessIndex != (definitions?.Definitions.Count ?? 0))
            throw new ArgumentException("History has no retained native binding.");
        Ids = Array.AsReadOnly(ids);
        Retention = retention;
        foreach (var credit in history.StorageCredits)
        {
            var owner = NativeFieldOrder.Find(history.Owners, credit.EntityId, static o => o.EntityId);
            if (owner?.Family != NativeBurnTargetFamily.Tree) continue;
            if (NativeFieldOrder.Find(entities, credit.EntityId, static b => b.EntityId) is not { } tree ||
                tree.Slots.SingleOrDefault(slot => slot.MaterialGeneration == TimberbornOwnedRemnantValidation.HarvestedStockGeneration) is not { } slot)
                throw new ArgumentException("Harvest stock credit requires a previously activated stock generation.");
            _creditSlots.Add(new(tree.TargetId, slot.SlotId));
        }
    }

    private static IReadOnlyList<TimberbornMaterialEntityBinding> OrderedBindings(IReadOnlyList<TimberbornMaterialEntityBinding> rows)
    {
        for (int i = 1; i < rows.Count; i++)
        {
            if (rows[i - 1].EntityId.CompareTo(rows[i].EntityId) < 0) continue;
            var ordered = NativeFieldOrder.ByIdentity(rows, static b => b.EntityId);
            for (int j = 1; j < ordered.Length; j++)
                if (ordered[j - 1].EntityId == ordered[j].EntityId)
                    throw new ArgumentException("Duplicate material binding identity.");
            return ordered;
        }
        return rows;
    }

    private static bool HasNewGeneration(IReadOnlyList<TimberbornMaterialSlotBinding> slots)
    {
        for (int i = 0; i < slots.Count; i++)
            if (slots[i].MaterialGeneration != 0) return true;
        return false;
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
        TimberbornOwnedRemnantValidation.CaptureDetachedHarvests(observation, _history,
            key => _retained.TryGetValue(key, out int i) ? _damage[i] : null);

    internal void Validate(FireSimSnapshot simulation, TimberbornConsequencePersistenceSnapshot damage)
    {
        var known = simulation.MaterialAuthority.KnownSlots;
        foreach (var slot in _creditSlots)
            if (!known.Contains(slot))
                throw new ArgumentException("Harvest stock credit requires a previously activated stock generation.");
        if (_unownedTargets.Count != 0 && known.Any(slot => _unownedTargets.Contains(slot.TargetId)))
            throw new ArgumentException("Known material origin has no canonical consequence history.");
        // Every valid damage amount is nonnegative. A second occurrence
        // cannot replace the first and a failed validation can be retried.
        Array.Fill(_damage, -1);
        int count = 0;
        foreach (var entry in damage.BurnDamageStates)
        {
            if (!_retained.TryGetValue(entry.TargetKey, out int i) || _damage[i] >= 0 || entry.DamageTaken < 0 ||
                entry.DamageTaken > _history.Owners[i].Profile!.Capacity || entry.LastDamagedTick > simulation.Tick)
                throw new ArgumentException("Complete body history has duplicate, extra, out-of-range, or future damage.");
            _damage[i] = entry.DamageTaken;
            count++;
        }
        if (count != _retained.Count) throw new ArgumentException("Complete body history is missing a retained owner's damage.");
    }
}
