using Wildfire.Core;
using OrderedIds = Wildfire.Timberborn.Persistence.TimberbornOwnedConsequenceSnapshot.OrderedIds;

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
    private readonly List<Guid>? _harvestedTrees;
    private readonly int _retainedCount;
    private readonly int[] _damage;
    private TimberbornConsequencePersistenceSnapshot? _indexedDamage;
    private uint _validatedTick;
    internal IReadOnlyList<Guid> Ids { get; }

    internal static bool IsPublishedOrder(IReadOnlyList<Guid> ids) => ids is OrderedIds;

    internal static Predicate<Guid> OwnerLookup(IReadOnlyList<Guid> ids) =>
        ids is OrderedIds ordered ? ordered.Has : new HashSet<Guid>(ids).Contains;

    // Only immutable, published bindings and definitions may leave the guarded
    // thread. Neither a simulator snapshot nor a native handle enters this job.
    internal static Task<OwnedHistoryAssociation> BuildAsync(TimberbornOwnedConsequenceSnapshot history,
        TimberbornMaterialBindingSnapshot bindings) => Task.Run(() => new OwnedHistoryAssociation(history, bindings));

    internal bool Matches(TimberbornOwnedConsequenceSnapshot history, TimberbornMaterialBindingSnapshot bindings) =>
        ReferenceEquals(_history, history) && ReferenceEquals(_bindings, bindings);

    internal OwnedHistoryAssociation(TimberbornOwnedConsequenceSnapshot history, TimberbornMaterialBindingSnapshot bindings)
    {
        _history = history;
        _bindings = bindings;
        var definitions = history.NativeDefinitions;
        var witnesses = definitions is null ? default : definitions.Rows;
        var entities = OrderedBindings(bindings.Entities);
        var owners = history.OwnerRows;
        _damage = new int[owners.Length];
        _unownedTargets = new();

        // Published bindings, history and witnesses have the same Guid order.
        // Legacy saves may also have unowned bindings or only retained witnesses.
        int index = 0, witnessIndex = 0;
        foreach (var binding in entities)
        {
            var owner = index < owners.Length ? owners[index] : null;
            if (owner is null || binding.EntityId != owner.EntityId)
            {
                if (PublishedSlots.HasNewGeneration(binding.Slots))
                    throw new ArgumentException("An unowned binding cannot contain harvested stock.");
                _unownedTargets.Add(binding.TargetId);
                continue;
            }
            if (owner.Retention == OwnedBodyRetention.RetainedBody)
                _retainedCount++;
            index++;

            OwnedNativeDefinitionWitness? witness = null;
            if (witnessIndex < witnesses.Length && witnesses[witnessIndex].EntityId == binding.EntityId)
            {
                witness = witnesses[witnessIndex++];
                if (!SameFootprint(binding.Slots, witness.LocalFootprint))
                    throw new ArgumentException("Native definition footprint differs from its durable local slot bindings.");
            }
            if (owner.Family == NativeBurnTargetFamily.Brush)
            {
                TimberbornBrush.RequireBinding(witness, binding.Slots);
                continue;
            }
            if (!PublishedSlots.HasNewGeneration(binding.Slots)) continue;
            if (owner.Family != NativeBurnTargetFamily.Tree ||
                definitions?.HasInventoryDeclarations != true ||
                witness?.InventoryDeclarations is not { Count: 1 } declarations ||
                declarations[0].Role != TimberbornNativeInventoryRole.GoodStack ||
                binding.Slots.Count(slot => slot.MaterialGeneration != 0) != 1 ||
                binding.Slots.Any(slot => slot.MaterialGeneration != 0 &&
                    (slot.MaterialGeneration != TimberbornOwnedRemnantValidation.HarvestedStockGeneration || slot.LocalCoordinates.Z != 0)))
                throw new ArgumentException("Noninitial material generation requires exact harvested-tree ground-stock history.");
            (_harvestedTrees ??= new()).Add(binding.EntityId);
        }
        if (index != owners.Length || witnessIndex != witnesses.Length)
            throw new ArgumentException("History has no retained native binding.");
        Ids = new OrderedIds(history);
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

    // Include retired identities. If one reappears, its ground stock still
    // cannot become a standing tree. Always read the current native evidence.
    internal void RequireRetainedHarvestState(TimberbornMaterialBindingSnapshot bindings, TimberbornOwnedRestoreObservation observation)
    {
        if (!ReferenceEquals(_bindings, bindings))
            throw new InvalidOperationException("Harvested tree index belongs to different material bindings.");
        if (_harvestedTrees is not null)
            foreach (var id in _harvestedTrees)
                TimberbornOwnedRemnantValidation.RequireHarvestedTree(id, observation);
#if WILDFIRE_VERIFY_PROJECTION
        TimberbornOwnedRemnantValidation.RequireRetainedHarvestState(bindings, observation);
#endif
    }

    internal static bool SameFootprint(IReadOnlyList<TimberbornMaterialSlotBinding> slots,
        IReadOnlyList<TimberbornCellCoordinates> footprint)
    {
        // Harvest can append the stock at the original tree base. It
        // contributes no new coordinate. Generations are checked separately.
        int count = slots.Count;
        if (count > 1 && count == footprint.Count + 1 && slots[0].LocalCoordinates == slots[count - 1].LocalCoordinates)
            count--;
        if (count == footprint.Count)
        {
            int i = 0;
            if (slots is PublishedSlots published && footprint is PublishedRows<TimberbornCellCoordinates> shape)
            {
                var rows = published.Rows;
                var cells = shape.Rows;
                while (i < count && rows[i].LocalCoordinates == cells[i]) i++;
            }
            else
            {
                while (i < count && slots[i].LocalCoordinates == footprint[i]) i++;
            }
            if (i == count) return true;
        }
        // Restored slots can have another order.
        return slots.Select(slot => slot.LocalCoordinates).ToHashSet().SetEquals(footprint);
    }

    // The caller consumes this index synchronously, before the next validation.
    internal HashSet<Guid> DetachedHarvests(TimberbornOwnedRestoreObservation observation) =>
        TimberbornOwnedRemnantValidation.CaptureDetachedHarvests(observation, _history,
            (ownerIndex, _) => _damage[ownerIndex]);

    internal void Validate(FireSimSnapshot simulation, TimberbornConsequencePersistenceSnapshot damage)
    {
        var known = simulation.MaterialAuthority.KnownSlots;
        foreach (var slot in _creditSlots)
            if (!known.Contains(slot))
                throw new ArgumentException("Harvest stock credit requires a previously activated stock generation.");
        if (_unownedTargets.Count != 0 && known.Any(slot => _unownedTargets.Contains(slot.TargetId)))
            throw new ArgumentException("Known material origin has no canonical consequence history.");
        // The live reader checks every value, including last-hit ticks. An
        // unchanged table stays valid as time advances. Independent inputs
        // can change in place and a failed rebuild may overwrite part of it.
        if (_indexedDamage is not null && ReferenceEquals(damage, _indexedDamage) && simulation.Tick >= _validatedTick) return;
        _indexedDamage = null;
        IndexDamage(simulation.Tick, damage.BurnDamageStates);
        if (TimberbornDamageReadings.IsCaptured(damage))
        {
            _indexedDamage = damage;
            _validatedTick = simulation.Tick;
        }
    }

    private void IndexDamage(uint tick, IReadOnlyList<TimberbornBurnDamagePersistenceEntry> rows)
    {
        // Every valid damage amount is nonnegative. A second occurrence
        // cannot replace the first and a failed validation can be retried.
        Array.Fill(_damage, -1);
        if (rows.Count != _retainedCount)
            throw new ArgumentException("Complete body history requires exactly one damage record per retained owner.");
        int next = 0;
        Dictionary<string, int>? skipped = null;
        for (int row = 0; row < rows.Count; row++)
        {
            var entry = rows[row];
            int i = FindOwner(entry.TargetKey);
            if (i < 0 || _damage[i] >= 0 || entry.DamageTaken < 0 ||
                entry.DamageTaken > _history.Owners[i].Profile!.Capacity || entry.LastDamagedTick > tick)
                throw new ArgumentException("Complete body history has duplicate, extra, out-of-range, or future damage.");
            _damage[i] = entry.DamageTaken;
        }

        // Native registrations follow owner order. A membership change appends
        // new damage records at the end. Index only the owners skipped on the
        // way to a match. Independent saves can still arrive in any order.
        int FindOwner(string key)
        {
            if (skipped is not null && skipped.TryGetValue(key, out int earlier)) return earlier;
            while (next < _history.Owners.Count)
            {
                int index = next++;
                var owner = _history.Owners[index];
                if (owner.Retention != OwnedBodyRetention.RetainedBody) continue;
                if (owner.TargetKey.StableId == key) return index;
                (skipped ??= new(StringComparer.Ordinal)).Add(owner.TargetKey.StableId, index);
            }
            return -1;
        }
    }
}
