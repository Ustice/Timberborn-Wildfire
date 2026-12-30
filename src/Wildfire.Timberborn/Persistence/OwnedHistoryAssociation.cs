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
    private uint _validatedTick;
    internal IReadOnlyList<Guid> Ids { get; }
    internal TimberbornConsequencePersistenceSnapshot? IndexedDamage { get; private set; }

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
        foreach (var binding in ReadRows(entities))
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

    private static ReadOnlySpan<T> ReadRows<T>(IReadOnlyList<T> rows) =>
        PublishedRows<T>.TryRead(rows, out var direct) ? direct : rows.ToArray();

    // The registry publishes its private array in owner order, including
    // after restore. Check that order before joining the three histories.
    private static IReadOnlyList<TimberbornMaterialEntityBinding> OrderedBindings(IReadOnlyList<TimberbornMaterialEntityBinding> rows)
    {
        if (rows is PublishedRows<TimberbornMaterialEntityBinding> published && InOrder(published.Rows)) return rows;
        if (rows is TimberbornMaterialEntityBinding[] array && InOrder(array)) return rows;

        var ordered = NativeFieldOrder.ByIdentity(rows, static b => b.EntityId);
        if (!InOrder(ordered)) throw new ArgumentException("Duplicate material binding identity.");
        return ordered;

        static bool InOrder(ReadOnlySpan<TimberbornMaterialEntityBinding> bindings)
        {
            for (int i = 1; i < bindings.Length; i++)
                if (bindings[i - 1].EntityId.CompareTo(bindings[i].EntityId) >= 0) return false;
            return true;
        }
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
        // This runs for every owner after a harvest. Read published rows
        // directly on Mono, even when the other side is an independent list.
        var bindings = slots is PublishedSlots published ? published.Rows : ReadRows(slots);
        var cells = footprint is PublishedRows<TimberbornCellCoordinates> local ? local.Rows : ReadRows(footprint);
        if (MatchesInOrder(bindings, cells)) return true;

        // Restored slots can have another order.
        return slots.Select(slot => slot.LocalCoordinates).ToHashSet().SetEquals(footprint);
    }

    private static bool MatchesInOrder(ReadOnlySpan<TimberbornMaterialSlotBinding> slots,
        ReadOnlySpan<TimberbornCellCoordinates> footprint)
    {
        // Harvest can append the stock at the original tree base. It
        // contributes no new coordinate. Generations are checked separately.
        if (slots.Length > 1 && slots.Length == footprint.Length + 1 && slots[0].LocalCoordinates == slots[^1].LocalCoordinates)
            slots = slots[..^1];
        if (slots.Length != footprint.Length) return false;
        for (int i = 0; i < slots.Length; i++)
        {
            var cell = slots[i].LocalCoordinates;
            ref readonly var other = ref footprint[i];
            if (cell.X != other.X || cell.Y != other.Y || cell.Z != other.Z) return false;
        }
        return true;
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
        if (IndexedDamage is not null && ReferenceEquals(damage, IndexedDamage) && simulation.Tick >= _validatedTick) return;
        IndexedDamage = null;
        IndexDamage(simulation.Tick, damage.BurnDamageStates);
        if (TimberbornDamageReadings.IsCaptured(damage))
        {
            IndexedDamage = damage;
            _validatedTick = simulation.Tick;
        }
    }

    private void IndexDamage(uint tick, IReadOnlyList<TimberbornBurnDamagePersistenceEntry> rows)
    {
        if (rows.Count != _retainedCount)
            throw new ArgumentException("Complete body history requires exactly one damage record per retained owner.");
        // An exact count and one use per key overwrite every retained amount,
        // even when retrying after a partially invalid ledger.
        var owners = _history.OwnerRows;
        bool contiguous = PublishedRows<TimberbornBurnDamagePersistenceEntry>.TryRead(rows, out var direct);
        int next = 0;
        Dictionary<string, int>? skipped = null;
        for (int row = 0; row < _retainedCount; row++)
        {
            var entry = contiguous ? direct[row] : rows[row];
            int i = TakeOwner(owners, entry.TargetKey);
            if (i < 0 || entry.DamageTaken < 0 ||
                entry.DamageTaken > owners[i].Profile!.Capacity || entry.LastDamagedTick > tick)
                throw new ArgumentException("Complete body history has duplicate, extra, out-of-range, or future damage.");
            _damage[i] = entry.DamageTaken;
        }

        // Each retained owner is consumed once, either in native order or
        // from the skipped set when an independent ledger arrives out of order.
        int TakeOwner(ReadOnlySpan<OwnedConsequenceOwner> history, string key)
        {
            if (skipped is { Count: > 0 } && skipped.Remove(key, out int earlier)) return earlier;
            while (next < history.Length)
            {
                int index = next++;
                var owner = history[index];
                if (owner.Retention != OwnedBodyRetention.RetainedBody) continue;
                if (owner.TargetKey.StableId == key) return index;
                (skipped ??= new(StringComparer.Ordinal)).Add(owner.TargetKey.StableId, index);
            }
            return -1;
        }
    }
}
