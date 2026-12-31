namespace Wildfire.Timberborn.Mapping;

public sealed record TimberbornMaterialSlotBinding(TimberbornCellCoordinates LocalCoordinates, uint SlotId, uint MaterialGeneration = 0);
public sealed record TimberbornMaterialEntityBinding(Guid EntityId, uint TargetId, uint NextSlotId,
    IReadOnlyList<TimberbornMaterialSlotBinding> Slots);
public sealed record TimberbornMaterialBindingSnapshot(int Version, uint NextTargetId,
    IReadOnlyList<TimberbornMaterialEntityBinding> Entities);

public sealed partial class TimberbornNativeMaterialRegistry
{
    // Only a sorted registry capture or a merge of unique ordered owners can
    // publish these rows. A read-only view alone says nothing about its order.
    private sealed class BindingRows : PublishedRows<TimberbornMaterialEntityBinding>
    {
        internal BindingRows(TimberbornMaterialEntityBinding[] rows) : base(rows) { }
    }

    internal static IReadOnlyList<TimberbornMaterialEntityBinding> BindingsInOwnerOrder(
        TimberbornMaterialBindingSnapshot snapshot)
    {
        var rows = snapshot.Entities;
        if (rows is BindingRows published)
        {
#if WILDFIRE_VERIFY_PROJECTION
            if (!InOrder(published.Rows)) throw new InvalidOperationException("Registry bindings lost owner order.");
#endif
            return published;
        }

        // Independent arrays and save inputs must prove their current order
        // on every read. Sort a private copy if the source is unordered.
        if (PublishedRows<TimberbornMaterialEntityBinding>.TryRead(rows, out var direct) && InOrder(direct)) return rows;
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

    // Every published collection is read-only and every element immutable. Only a
    // successful reconciliation or restore changes durable binding authority.
    public TimberbornMaterialBindingSnapshot CaptureBindings() => _capturedBindings ??= new(
        _targets.HasGenerations ? 2 : 1, _nextTargetId,
        new BindingRows(_entries.OrderBy(pair => pair.Key)
            .Select(pair => CaptureBinding(pair.Key, pair.Value)).ToArray()));

    private static TimberbornMaterialEntityBinding CaptureBinding(Guid id, Entry entry) =>
        new(id, entry.TargetId, entry.NextSlotId, new PublishedSlots(entry.Slots.OrderBy(slot => slot.Value)
            .Select(slot => new TimberbornMaterialSlotBinding(slot.Key.Coordinates, slot.Value, slot.Key.Generation)).ToArray()));

    // Both inputs are unique and sorted by Guid. New targets always have at least
    // one slot. Hidden targets keep their durable bindings even after retirement.
    private static TimberbornMaterialBindingSnapshot MergeBindings(TimberbornMaterialBindingSnapshot previous,
        RegistryMap<Guid, Entry> staged, List<Guid> extended, uint nextTarget)
    {
        if (previous.Entities is not BindingRows published)
            throw new InvalidOperationException("Expected the registry's own binding snapshot.");
        var prior = published.Rows;
        var merged = new TimberbornMaterialEntityBinding[staged.Count];
        int read = 0, write = 0, version = previous.Version;
        foreach (var id in extended)
        {
            while (read < prior.Length && prior[read].EntityId.CompareTo(id) < 0)
                merged[write++] = prior[read++];
            if (read < prior.Length && prior[read].EntityId == id) read++;
            var binding = CaptureBinding(id, staged[id]);
            if (PublishedSlots.HasNewGeneration(binding.Slots)) version = 2;
            merged[write++] = binding;
        }
        var tail = prior[read..];
        if (tail.Length != merged.Length - write) throw new InvalidOperationException("Incomplete material binding merge.");
        tail.CopyTo(merged.AsSpan(write));
        return new(version, nextTarget, new BindingRows(merged));
    }

    /// <summary>Restore before world projection. This is not permission to synthesize GPU archives or fresh fuel.</summary>
    public void RestoreBindings(TimberbornMaterialBindingSnapshot snapshot)
    {
        if (_entries.Count != 0) throw new InvalidOperationException("Bindings restore requires a fresh registry.");
        if (snapshot.Version is not (1 or 2) || snapshot.NextTargetId == 0) throw new ArgumentException("Unsupported material binding snapshot.");
        if (snapshot.Version == 2 && !snapshot.Entities.SelectMany(entity => entity.Slots).Any(slot => slot.MaterialGeneration != 0))
            throw new ArgumentException("Extended material bindings require a noninitial generation.");
        var staged = new RegistryMap<Guid, Entry>(snapshot.Entities.Count);
        var targetIds = new HashSet<uint>();
        foreach (var binding in snapshot.Entities)
        {
            if (binding.EntityId == Guid.Empty || binding.TargetId == 0 || binding.TargetId >= snapshot.NextTargetId ||
                binding.NextSlotId == 0 || !targetIds.Add(binding.TargetId))
                throw new ArgumentException("Material target bindings must be unique, nonzero and below the allocation cursor.");
            var entry = new Entry(binding.TargetId) { NextSlotId = binding.NextSlotId };
            var slots = new HashSet<uint>();
            foreach (var slot in binding.Slots)
            {
                if (slot.SlotId == 0 || slot.SlotId >= binding.NextSlotId || !slots.Add(slot.SlotId) ||
                    slot.LocalCoordinates.X < 0 || slot.LocalCoordinates.Y < 0 || slot.LocalCoordinates.Z < 0 ||
                    (snapshot.Version == 1 && slot.MaterialGeneration != 0) ||
                    !entry.Slots.TryAdd(new(slot.MaterialGeneration, slot.LocalCoordinates), slot.SlotId))
                    throw new ArgumentException("Local slot bindings must be bijective and below the allocation cursor.");
            }
            if (!staged.TryAdd(binding.EntityId, entry)) throw new ArgumentException("Duplicate native entity binding.");
        }
        var targets = TargetIndex.Build(staged, snapshot.NextTargetId);
        _copy = null;
        _active = null;
        _entries = staged;
        _targets = targets;
        _nextTargetId = snapshot.NextTargetId;
        _capturedBindings = null;
    }
}
