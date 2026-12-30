using System.Runtime.CompilerServices;
using Wildfire.Core;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Mapping;

// Permissions belong to one plan. The registry already assigns a distinct
// nonzero target to every Guid, including hidden and retired material.
internal sealed class MaterialPlanOwners
{
    [Flags]
    private enum State : byte { None = 0, Retired = 1, Retained = 2, Fresh = 4, Detached = 8, Seen = 16 }

    // A weak key lets a discarded registry page and its index expire together.
    private readonly ConditionalWeakTable<IReadOnlyDictionary<int, TimberbornResolvedMaterialCell>, OwnerPage> _pages = new();
    private State[] _rows = Array.Empty<State>();
    private Dictionary<uint, State>? _overflow;
    private uint[] _selectedSlots = Array.Empty<uint>();
    private HashSet<FireSimMaterialIdentity>? _otherSlots;
    private int _missing;

    internal void Prepare(TimberbornNativeMaterialRegistry registry, IReadOnlyList<TimberbornMaterialEntityBinding> bindings,
        IEnumerable<KeyValuePair<Guid, OwnedBodyRetention>> owners,
        IReadOnlyCollection<Guid> eligible, IReadOnlyCollection<Guid> detached)
    {
        int count = bindings.Count;
        // Sparse legacy IDs can approach uint.MaxValue even for a single body.
        if (_rows.Length <= count)
        {
            _rows = new State[Math.Max(count + 1, 2 * _rows.Length)];
            _selectedSlots = new uint[_rows.Length];
        }
        int bound = 0;
        foreach (var (id, retention) in owners)
        {
            // Histories and published bindings share Guid order. Independent
            // callers can supply another order, so verify every identity.
            var binding = bound < count ? bindings[bound] : null;
            uint target = binding?.EntityId == id ? binding.TargetId : registry.TargetIdFor(id);
            if (Get(target) != State.None || retention is not (OwnedBodyRetention.RetainedBody or OwnedBodyRetention.RetiredNativeOwner))
                throw new ArgumentException("Invalid or duplicate canonical owner retention.");
            bool retained = retention == OwnedBodyRetention.RetainedBody;
            Set(target, retained ? State.Retained : State.Retired);
            if (retained) _missing++;
            bound++;
        }
        if (bound != count) throw new ArgumentException("A native binding is missing canonical owner retention.");

        // Native plans only supply the harvest grants established by remnant
        // validation. Ordinary first activations use the current observation.
        foreach (var id in eligible) Mark(registry.TargetIdFor(id), State.Fresh);
        foreach (var id in detached)
        {
            Mark(registry.TargetIdFor(id), State.Detached);
            _missing--;
        }
    }

    private void Mark(uint target, State permission)
    {
        if (Get(target) != State.Retained)
            throw new ArgumentException("Fresh and detached owners must be unique, retained and disjoint.");
        Set(target, State.Retained | permission);
    }

    // Count each owner once, even when several slots or hidden contributors
    // refer to it. No detached owner may appear in the desired projection.
    internal bool Contribute(uint target)
    {
        var row = Get(target);
        if ((row & (State.Retained | State.Detached)) != State.Retained) return false;
        if ((row & State.Seen) == 0)
        {
            Set(target, row | State.Seen);
            _missing--;
        }
        return true;
    }

    // A slot may contribute to overlapping material, but can be selected at
    // most once. Each common target needs just one word for slots 1 through 32.
    // Sparse saved IDs and larger footprints retain the full identity.
    internal bool SelectOnce(FireSimMaterialIdentity slot)
    {
        if (slot.TargetId >= _selectedSlots.Length || slot.SlotId is 0 or > 32)
            return (_otherSlots ??= new()).Add(slot);
        ref uint word = ref _selectedSlots[slot.TargetId];
        uint mask = 1u << ((int)slot.SlotId - 1);
        if ((word & mask) != 0) return false;
        word |= mask;
        return true;
    }

    internal bool Complete => _missing == 0;

    internal void ValidateDesired(TimberbornNativeMaterialRegistry registry)
    {
        foreach (var cells in registry.DesiredPages)
        {
            if (!_pages.TryGetValue(cells, out var page))
            {
                page = new OwnerPage(cells, registry);
                _pages.Add(cells, page);
            }
            page.Verify(cells, registry);
            foreach (uint target in page.Targets)
                if (!Contribute(target))
                    throw new InvalidOperationException("Every desired contributor requires a retained canonical owner.");
            foreach (var slot in page.Selected)
                if (!SelectOnce(slot))
                    throw new InvalidOperationException("A desired material slot cannot occupy two cells.");
        }
        if (!Complete)
            throw new InvalidOperationException("Every retained native owner requires a desired projection, including wholly hidden owners; absence cannot imply suspension.");
    }

    internal bool CanActivate(uint target) => (Get(target) & State.Fresh) != 0;

    private State Get(uint target) => target < _rows.Length ? _rows[target] :
        _overflow is not null && _overflow.TryGetValue(target, out var state) ? state : State.None;

    private void Set(uint target, State state)
    {
        if (target < _rows.Length) _rows[target] = state;
        else (_overflow ??= new())[target] = state;
    }

    internal void Clear()
    {
        Array.Clear(_rows, 0, _rows.Length);
        _overflow?.Clear();
        Array.Clear(_selectedSlots, 0, _selectedSlots.Length);
        _otherSlots?.Clear();
        _missing = 0;
    }

    // A nonempty page can only be shared through the registry's copy-on-write
    // path. Bindings are append-only there. Check each Guid and slot when
    // indexing the page, but never cache permission or cross-page uniqueness.
    private sealed class OwnerPage
    {
        internal readonly uint[] Targets;
        internal readonly FireSimMaterialIdentity[] Selected;

        internal OwnerPage(IReadOnlyDictionary<int, TimberbornResolvedMaterialCell> cells,
            TimberbornNativeMaterialRegistry registry)
        {
            int contributors = 0, selected = 0;
            foreach (var cell in cells.Values)
            {
                contributors += cell.Contributors.Count;
                if (cell.Owner.HasValue) selected++;
            }
            Targets = new uint[contributors];
            Selected = new FireSimMaterialIdentity[selected];

            int nextOwner = 0, nextSlot = 0;
            foreach (var cell in cells.Values)
            {
                var sources = cell.Contributors;
                for (int i = 0; i < sources.Count; i++)
                {
                    var owner = sources[i].Owner;
                    if (!registry.IsBound(owner))
                        throw new InvalidOperationException("Every desired contributor requires its exact native binding.");
                    Targets[nextOwner++] = owner.TargetId;
                }
                if (cell.Owner is { } chosen)
                    Selected[nextSlot++] = new(chosen.TargetId, chosen.SlotId);
            }
        }

        [System.Diagnostics.Conditional("WILDFIRE_VERIFY_PROJECTION")]
        [System.Diagnostics.Conditional("WILDFIRE_AUDIT_FIELD_DELTAS")]
        internal void Verify(IReadOnlyDictionary<int, TimberbornResolvedMaterialCell> cells,
            TimberbornNativeMaterialRegistry registry)
        {
            var contributors = cells.Values.SelectMany(cell => cell.Contributors).Select(source => source.Owner);
            var selected = cells.Values.Select(cell => cell.Owner).OfType<TimberbornMaterialOwner>()
                .Select(owner => new FireSimMaterialIdentity(owner.TargetId, owner.SlotId));
            if (!Targets.SequenceEqual(contributors.Select(owner => owner.TargetId)) ||
                !contributors.All(registry.IsBound) || !Selected.SequenceEqual(selected))
                throw new InvalidOperationException("Indexed material owners differ from the published cells.");
        }
    }
}
