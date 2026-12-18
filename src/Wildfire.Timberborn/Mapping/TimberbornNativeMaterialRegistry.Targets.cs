namespace Wildfire.Timberborn.Mapping;

public sealed partial class TimberbornNativeMaterialRegistry
{
    // Most bodies have consecutive slot IDs starting at one. Gaps from
    // restored bindings and harvested stock require exact per-slot evidence.
    private readonly record struct Target(Guid EntityId, uint Count, Dictionary<uint, uint>? Slots)
    {
        internal bool TryGeneration(uint slot, out uint generation)
        {
            if (Slots is not null) return Slots.TryGetValue(slot, out generation);
            generation = 0;
            return slot != 0 && slot <= Count;
        }
    }

    // New crops and replanted trees append durable IDs. Rebuilding the lookup
    // for the entire settlement on each planting used to copy every slot.
    private sealed class TargetIndex
    {
        private const int PageSize = 128;
        internal static readonly TargetIndex Empty = new(0);
        private readonly Target[][] _pages;
        private readonly Dictionary<uint, Target>? _sparse;
        internal bool HasGenerations { get; private set; }

        private TargetIndex(int count, bool sparse = false)
        {
            _pages = sparse ? Array.Empty<Target[]>() : new Target[(count + PageSize - 1) / PageSize][];
            if (sparse) _sparse = new(count);
        }

        internal Target Lookup(uint id)
        {
            if (_sparse is not null) return _sparse.TryGetValue(id, out var target) ? target : default;
            if (id == 0 || (id - 1) / PageSize >= _pages.Length) return default;
            return _pages[(id - 1) / PageSize][(id - 1) % PageSize];
        }

        internal static TargetIndex Build(MaterialPages<Guid, Entry> entries, uint nextTarget)
        {
            // Restore validates unique nonzero IDs below the cursor. A sparse
            // save can have a very high cursor even with only one target.
            var index = new TargetIndex(entries.Count, nextTarget - 1 != entries.Count);
            foreach (var pair in entries) index.Write(pair.Key, pair.Value, null);
            index.Verify(entries);
            return index;
        }

        internal TargetIndex Extend(MaterialPages<Guid, Entry> entries, List<Guid> changed, uint nextTarget)
        {
            if (_sparse is not null || nextTarget - 1 != entries.Count) return Build(entries, nextTarget);
            var next = new TargetIndex(entries.Count) { HasGenerations = HasGenerations };
            Array.Copy(_pages, next._pages, _pages.Length);
            foreach (var id in changed) next.Write(id, entries[id], this);
            next.Verify(entries);
            return next;
        }

        [System.Diagnostics.Conditional("WILDFIRE_VERIFY_PROJECTION")]
        private void Verify(MaterialPages<Guid, Entry> entries)
        {
            bool generated = false;
            foreach (var pair in entries)
            {
                var target = Lookup(pair.Value.TargetId);
                if (target.EntityId != pair.Key || target.Count != pair.Value.Slots.Count)
                    throw new InvalidOperationException("Material target differs from its retained binding.");
                foreach (var slot in pair.Value.Slots)
                {
                    if (!target.TryGeneration(slot.Value, out var generation) || generation != slot.Key.Generation)
                        throw new InvalidOperationException("Material generation differs from its retained slot.");
                    generated |= generation != 0;
                }
            }
            if (generated != HasGenerations)
                throw new InvalidOperationException("Material binding version disagrees with its slots.");
        }

        private void Write(Guid id, Entry entry, TargetIndex? previous)
        {
            bool generated = false;
            foreach (var slot in entry.Slots.Keys)
                if (slot.Generation != 0) { generated = true; break; }
            HasGenerations |= generated;
            var slots = generated || entry.NextSlotId - 1 != entry.Slots.Count
                ? entry.Slots.ToDictionary(p => p.Value, p => p.Key.Generation) : null;
            var target = new Target(id, (uint)entry.Slots.Count, slots);
            if (_sparse is not null)
            {
                _sparse.Add(entry.TargetId, target);
                return;
            }
            uint offset = entry.TargetId - 1;
            uint page = offset / PageSize;
            var rows = _pages[page];
            if (rows is null) rows = _pages[page] = new Target[PageSize];
            else if (previous is not null && page < previous._pages.Length &&
                     ReferenceEquals(rows, previous._pages[page]))
                rows = _pages[page] = (Target[])rows.Clone();
            rows[offset % PageSize] = target;
        }
    }
}
