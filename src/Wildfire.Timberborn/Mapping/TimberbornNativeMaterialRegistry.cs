using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public sealed record TimberbornMaterialSlotBinding(TimberbornCellCoordinates LocalCoordinates, uint SlotId, uint MaterialGeneration = 0);
public sealed record TimberbornMaterialEntityBinding(Guid EntityId, uint TargetId, uint NextSlotId,
    IReadOnlyList<TimberbornMaterialSlotBinding> Slots);
public sealed record TimberbornMaterialBindingSnapshot(int Version, uint NextTargetId,
    IReadOnlyList<TimberbornMaterialEntityBinding> Entities);

/// <summary>
/// Desired native projections and durable token bindings only. GPU active slots, remaining fuel and
/// archives belong exclusively to the simulator coordinator.
/// </summary>
public sealed partial class TimberbornNativeMaterialRegistry
{
    private readonly FireGrid _grid;
    private readonly TimberbornMaterialBaseline _baseline;
    private RegistryMap<Guid, Entry> _entries;
    private TargetIndex _targets = TargetIndex.Empty;
    private RegistryMap<int, TimberbornResolvedMaterialCell> _cells;

    // Keep the resolver's footprint union for one transition. A scan holds
    // its source map alive. The next registry need not retain it.
    private sealed record FootprintChange(WeakReference<RegistryMap<int, TimberbornResolvedMaterialCell>> Source,
        HashSet<int> Cells);
    private FootprintChange? _change;

    internal IReadOnlyCollection<int>? ChangedFootprintsFrom(TimberbornNativeMaterialRegistry prior)
    {
        if (!ReferenceEquals(_baseline, prior._baseline)) return null;
        if (ReferenceEquals(_cells, prior._cells)) return Array.Empty<int>();
        return _change is { } change && change.Source.TryGetTarget(out var source) &&
            ReferenceEquals(source, prior._cells) ? change.Cells : null;
    }

    // Only cells with contributors but no selected owner expose their
    // baseline. Keep this count paired with the same published map.
    private int _exposedCellCount;
    // Active projections include hidden contributors. Retired owners remain
    // in the durable bindings, but need no work during the next comparison.
    private CapturedProjections? _active;
    private uint _nextTargetId = 1;
    private TimberbornMaterialBindingSnapshot? _capturedBindings;

    internal FireGrid Grid => _grid;
    internal TimberbornMaterialBaseline Baseline => _baseline;
    internal ReadOnlySpan<byte> BaselineCodes => _baseline.Codes;
    internal uint TargetIdFor(Guid id) => _entries.TryGetValue(id, out var entry) ? entry.TargetId :
        throw new ArgumentException("Expected a bound native owner.", nameof(id));
    internal bool HasEntityBinding(Guid id) => _entries.ContainsKey(id);
    // Reconcile publishes a new map; the returned read view remains stable for a guarded plan.
    internal IReadOnlyDictionary<int, TimberbornResolvedMaterialCell> DesiredCells => _cells;
    internal FireSimBaselineDefinition GetBaselineDefinition(int cellIndex) => _baseline.GetCell(cellIndex);

    public TimberbornNativeMaterialRegistry(FireGrid grid, IEnumerable<int> solidTerrainCells)
        : this(new TimberbornMaterialBaseline(grid, solidTerrainCells.Distinct().Select(cell =>
            new KeyValuePair<int, FireSimBaselineDefinition>(cell, FireSimBaselineDefinition.SolidTerrain))))
    {
    }

    public TimberbornNativeMaterialRegistry(TimberbornMaterialBaseline baseline)
    {
        _baseline = baseline ?? throw new ArgumentNullException(nameof(baseline));
        _grid = baseline.Grid;
        _entries = new();
        _cells = new();
    }

    private TimberbornNativeMaterialRegistry(TimberbornNativeMaterialRegistry source, TimberbornMaterialBaseline baseline)
    {
        _baseline = baseline;
        _grid = baseline.Grid;
        _entries = source._entries;
        _cells = source._cells;
        _exposedCellCount = source._exposedCellCount;
        _targets = source._targets;
        _nextTargetId = source._nextTargetId;
        _capturedBindings = source.CaptureBindings();
    }

    // Stage without publishing. Reconcile replaces both maps and clones entries
    // before mutation, so an unchanged binding or projection may be shared safely.
    internal TimberbornNativeMaterialRegistry WithUpdates(MaterialLayoutUpdates updates,
        TimberbornInitialEnvironmentCapture environment)
    {
        if (environment.Grid != Grid) throw new ArgumentException("Native grid changed during refresh.");
        var baseline = updates.RefreshBaseline ? TimberbornMaterialBaseline.FromEnvironment(environment) : _baseline;
        var changes = updates.MaterialChanges;
        var replacements = changes.Count == 0
            ? Array.Empty<TimberbornMaterialProjection>() : new TimberbornMaterialProjection[changes.Count];
        for (int i = 0; i < changes.Count; i++)
        {
            var body = changes[i];
            var replacement = body.Material;
            if (body.IsHarvestedTree || body.Shape is not (TimberbornInitialBodyShape.Structure or
                TimberbornInitialBodyShape.Stockpile or TimberbornInitialBodyShape.RecoveredGoodStack or
                TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop) ||
                _entries[body.EntityId].Projection is not { } old || old.MaterialGeneration != replacement.MaterialGeneration ||
                !old.Footprint.SequenceEqual(replacement.Footprint))
                throw new InvalidOperationException("Material refresh requires the same body and slot bindings.");
            replacements[i] = replacement;
        }
        // Growth can add a contributor where the previous cell was empty.
        // Re-resolve only affected cells, including hidden and overlapping stock.
        var next = Stage(baseline, replacements, Array.Empty<Guid>());
        next._active = _active?.Replace(replacements);
        return next;
    }

    // Both partial refreshes and complete observations stage the same way.
    // A baseline-only change can still affect a cell with no selected owner.
    private TimberbornNativeMaterialRegistry Stage(TimberbornMaterialBaseline baseline,
        IReadOnlyList<TimberbornMaterialProjection> changed, IReadOnlyCollection<Guid> removed)
    {
        var next = new TimberbornNativeMaterialRegistry(this, baseline);
        if (changed.Count != 0 || removed.Count != 0)
        {
            next.ApplyChanges(changed, removed, this);
            return next;
        }

        var affected = ExposedBaselineChanges(baseline);
        if (affected.Count == 0)
        {
            next._copy = _copy;
            _copy = null;
        }
        else (next._cells, next._exposedCellCount) = next.ResolveCells(_entries, this, affected, changed, TakeCopy());
        return next;
    }

    // A recovered pile may still exist after losing all burnable goods.
    // Its contributor survives, but its unowned cell exposes the terrain.
    private HashSet<int> ExposedBaselineChanges(TimberbornMaterialBaseline baseline)
    {
        var affected = new HashSet<int>();
        if (_exposedCellCount != 0 && !ReferenceEquals(baseline, _baseline))
            foreach (var pair in _cells)
                if (pair.Value.Owner is null && _baseline.Codes[pair.Key] != baseline.Codes[pair.Key])
                    affected.Add(pair.Key);
        return affected;
    }

    /// <summary>Resolve retained origin identity, including hidden/removed projections. Never resolve through the current cell.</summary>
    public bool TryResolveOrigin(uint targetId, out Guid entityId)
    {
        entityId = _targets.Lookup(targetId).EntityId;
        return entityId != Guid.Empty;
    }

    internal bool IsBound(TimberbornMaterialOwner owner)
    {
        var target = _targets.Lookup(owner.TargetId);
        return target.EntityId != Guid.Empty && target.EntityId == owner.EntityId &&
            target.TryGeneration(owner.SlotId, out _);
    }

    /// <summary>Retained footprint identity, including hidden and removed slots; independent of current location.</summary>
    public bool IsSlotBound(uint targetId, uint slotId) =>
        _targets.Lookup(targetId).TryGeneration(slotId, out _);

    internal uint GetMaterialGeneration(uint targetId, uint slotId) =>
        _targets.Lookup(targetId).TryGeneration(slotId, out uint generation) ? generation :
            throw new ArgumentException("Material origin has no retained slot binding.");

    internal void ValidateOriginCellIndex(int cellIndex) => _grid.FromIndex(cellIndex);

    public TimberbornResolvedMaterialCell ResolveCell(int cellIndex)
    {
        _grid.FromIndex(cellIndex);
        return _cells.TryGetValue(cellIndex, out var resolved) ? resolved :
            TimberbornMaterialResolver.Resolve(cellIndex, _baseline.GetCell(cellIndex), Array.Empty<TimberbornMaterialContributor>());
    }

    /// <summary>Only an uncovered cell may reveal its baseline; lower native contributors must win first.</summary>
    public FireSimMaterialHandoffRequest CreateBaselineRequest(int cellIndex, FireSimMaterialIdentity expectedGpuOwner)
    {
        if (ResolveCell(cellIndex).Owner is not null)
            throw new InvalidOperationException("A current native contributor must not be replaced with unowned baseline.");
        return FireSimMaterialHandoffRequest.SetBaseline(cellIndex, expectedGpuOwner, _baseline.GetCell(cellIndex));
    }

    /// <summary>
    /// First activation only, using the current resolved native projection. This never allocates a binding
    /// or accepts a caller-supplied incoming identity/definition. Known slots need their GPU-retained state.
    /// </summary>
    public FireSimMaterialHandoffRequest CreateFirstActivationRequest(int cellIndex,
        FireSimMaterialIdentity expectedGpuOwner, IFireSimMaterialHandoffSimulator simulator)
    {
        if (simulator is null) throw new ArgumentNullException(nameof(simulator));
        var resolved = ResolveCell(cellIndex);
        var owner = resolved.Owner ?? throw new InvalidOperationException("First activation requires a current native material projection.");
        var identity = new FireSimMaterialIdentity(owner.TargetId, owner.SlotId);
        if (simulator.IsSlotKnown(identity))
            throw new InvalidOperationException("Previously activated native slots require retained GPU material.");
        return FireSimMaterialHandoffRequest.Fresh(cellIndex, expectedGpuOwner, identity, resolved.Definition());
    }

    // Starting from this registry's own published bindings preserves archived
    // identities. Only projections present in the new observation remain active.
    internal TimberbornNativeMaterialRegistry Rebuild(TimberbornMaterialBaseline baseline,
        IReadOnlyList<TimberbornMaterialProjection> projections)
    {
        if (baseline.Grid != Grid) throw new ArgumentException("Cannot reuse bindings across different grids.");
        var current = CapturedProjections.Capture(projections);
        var ordered = current.Rows;
        var changed = new List<TimberbornMaterialProjection>();
        var removed = new List<Guid>();
        int cursor = 0;
        // Restore and public reconciliation leave no complete observation.
        // In that case walk the durable bindings and skip inactive owners.
        var bindings = CaptureBindings().Entities;
        int count = _active?.Count ?? bindings.Count;
        for (int i = 0; i < count; i++)
        {
            var prior = _active is null ? _entries[bindings[i].EntityId].Projection : _active[i];
            if (prior is null) continue;
            if (cursor < ordered.Length && ReferenceEquals(prior, ordered[cursor]))
            {
                cursor++;
                continue;
            }
            while (cursor < ordered.Length && ordered[cursor].EntityId.CompareTo(prior.EntityId) < 0)
                changed.Add(ordered[cursor++]);

            if (cursor == ordered.Length || ordered[cursor].EntityId != prior.EntityId)
            {
                removed.Add(prior.EntityId);
                continue;
            }
            var replacement = ordered[cursor++];
            if (!ReferenceEquals(prior, replacement)) changed.Add(replacement);
        }
        while (cursor < ordered.Length) changed.Add(ordered[cursor++]);
        var next = Stage(baseline, changed, removed);
        next._active = current;
        return next;
    }

    public void Reconcile(IEnumerable<TimberbornMaterialProjection> projections, IEnumerable<Guid> removals)
    {
        var incoming = projections.ToArray();
        var removed = removals.ToHashSet();
        if (incoming.Select(projection => projection.EntityId).Distinct().Count() != incoming.Length ||
            incoming.Any(projection => removed.Contains(projection.EntityId)))
            throw new ArgumentException("Each native entity must have exactly one operation in a reconciliation.");
        ApplyChanges(incoming, removed, null);
    }

    private void ApplyChanges(IReadOnlyList<TimberbornMaterialProjection> incoming, IEnumerable<Guid> removed,
        TimberbornNativeMaterialRegistry? previous)
    {
        var affected = previous?.ExposedBaselineChanges(_baseline);
        // An entry is immutable after publication. Clone before changing a
        // projection or allocating slots, even if the old owner is disappearing.
        var copy = previous?.TakeCopy();
        var staged = copy?.Entries ?? new RegistryMap<Guid, Entry>(_entries);
        uint nextTarget = _nextTargetId;
        List<Guid>? extended = null;
        foreach (Guid id in removed)
            if (staged.TryGetValue(id, out var old) && old.Projection is not null)
            {
                IncludeOldFootprint(old);
                var detached = old.Clone();
                detached.Projection = null;
                staged[id] = detached;
            }
        foreach (var projection in incoming.OrderBy(projection => projection.EntityId))
        {
            if (!staged.TryGetValue(projection.EntityId, out var entry))
            {
                uint target = nextTarget;
                nextTarget = checked(nextTarget + 1);
                entry = new Entry(target);
                staged.Add(projection.EntityId, entry);
            }
            else
            {
                if (ReferenceEquals(entry.Projection, projection)) continue;
                IncludeOldFootprint(entry);
                entry = entry.Clone();
                staged[projection.EntityId] = entry;
            }
            uint firstNewSlot = entry.NextSlotId;
            foreach (var slot in CapturedFootprint.InLocalOrder(projection.Footprint))
            {
                _grid.FromIndex(slot.CellIndex);
                affected?.Add(slot.CellIndex);
                if (slot.LocalCoordinates.X < 0 || slot.LocalCoordinates.Y < 0 || slot.LocalCoordinates.Z < 0)
                    throw new ArgumentException("Native local footprint coordinates cannot be negative.");
                var key = new SlotKey(projection.MaterialGeneration, slot.LocalCoordinates);
                if (!entry.Slots.ContainsKey(key))
                {
                    uint id = entry.NextSlotId;
                    entry.NextSlotId = checked(id + 1);
                    entry.Slots.Add(key, id);
                }
            }
            if (previous is not null && entry.NextSlotId != firstNewSlot)
                (extended ??= new()).Add(projection.EntityId);
            entry.Projection = projection;
        }
        // Slots are append-only. Moving or hiding an existing projection does
        // not change its durable identity. Validate overlaps before publication.
        var cells = ResolveCells(staged, previous, affected, incoming, copy);
        var targets = previous is null ? TargetIndex.Build(staged, nextTarget) :
            extended is null ? previous._targets : previous._targets.Extend(staged, extended, nextTarget);
        var snapshot = previous?._capturedBindings;
        if (snapshot is not null && extended is not null)
            snapshot = MergeBindings(snapshot, staged, extended, nextTarget);
        _copy = null;
        _active = null;
        _entries = staged;
        _targets = targets;
        _change = previous is not null && affected is not null
            ? new(new(previous._cells), affected) : null;
        (_cells, _exposedCellCount) = cells;
        _nextTargetId = nextTarget;
        _capturedBindings = snapshot;

        void IncludeOldFootprint(Entry entry)
        {
            if (affected is null || entry.Projection is null) return;
            foreach (var slot in entry.Projection.Footprint) affected.Add(slot.CellIndex);
        }
    }

    // Every published collection is read-only and every element immutable. Only a
    // successful reconciliation or restore changes durable binding authority.
    public TimberbornMaterialBindingSnapshot CaptureBindings() => _capturedBindings ??= new(
        _targets.HasGenerations ? 2 : 1, _nextTargetId,
        new PublishedRows<TimberbornMaterialEntityBinding>(_entries.OrderBy(pair => pair.Key)
            .Select(pair => CaptureBinding(pair.Key, pair.Value)).ToArray()));

    private static TimberbornMaterialEntityBinding CaptureBinding(Guid id, Entry entry) =>
        new(id, entry.TargetId, entry.NextSlotId, new PublishedSlots(entry.Slots.OrderBy(slot => slot.Value)
            .Select(slot => new TimberbornMaterialSlotBinding(slot.Key.Coordinates, slot.Value, slot.Key.Generation)).ToArray()));

    // Both inputs are unique and sorted by Guid. New targets always have at least
    // one slot. Hidden targets keep their durable bindings even after retirement.
    private static TimberbornMaterialBindingSnapshot MergeBindings(TimberbornMaterialBindingSnapshot previous,
        RegistryMap<Guid, Entry> staged, List<Guid> extended, uint nextTarget)
    {
        if (previous.Entities is not PublishedRows<TimberbornMaterialEntityBinding> published)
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
        return new(version, nextTarget, new PublishedRows<TimberbornMaterialEntityBinding>(merged));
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

    private (RegistryMap<int, TimberbornResolvedMaterialCell> Cells, int Exposed) ResolveCells(
        RegistryMap<Guid, Entry> entries,
        TimberbornNativeMaterialRegistry? previous, HashSet<int>? affected,
        IReadOnlyList<TimberbornMaterialProjection> incoming, RegistryCopy? copy)
    {
        var groups = new Dictionary<int, List<TimberbornMaterialContributor>>(affected?.Count ?? entries.Count);
        RegistryMap<int, TimberbornResolvedMaterialCell> cells;
        int exposed = 0;
        if (previous is null || affected is null)
        {
            // Independent reconstruction for initial projection and public reconciliation.
            foreach (var entry in entries.Values)
                if (entry.Projection is { } projection) AddProjection(entry, projection);
            cells = new(groups.Count);
        }
        else
        {
            exposed = previous._exposedCellCount;
            if (affected.Count == 0) return (previous._cells, exposed);
            cells = copy?.Cells ?? new(previous._cells);
            foreach (int index in affected)
            {
                if (!cells.Remove(index, out var prior)) continue;
                if (prior.Owner is null) exposed--;
                // Even hidden contributors were retained. Every moved, replaced or
                // retired entry was cloned above, so only untouched ones survive.
                foreach (var contributor in prior.Contributors)
                {
                    var id = contributor.Owner.EntityId;
                    if (ReferenceEquals(entries[id], previous._entries[id])) Add(index, contributor);
                }
            }
            foreach (var projection in incoming) AddProjection(entries[projection.EntityId], projection);
        }
        foreach (var pair in groups)
        {
            var cell = TimberbornMaterialResolver.Resolve(pair.Key, _baseline.GetCell(pair.Key), pair.Value);
            if (cell.Owner is null) exposed++;
            cells.Add(pair.Key, cell);
        }
#if WILDFIRE_VERIFY_PROJECTION
        if (exposed != cells.Values.Count(cell => cell.Owner is null))
            throw new InvalidOperationException("Exposed material coverage differs from a full scan.");
#endif
        return (cells, exposed);

        void AddProjection(Entry entry, TimberbornMaterialProjection projection)
        {
            for (int i = 0; i < projection.ExposedFootprint.Count; i++)
            {
                var slot = projection.ExposedFootprint[i];
                uint id = entry.Slots[new(projection.MaterialGeneration, slot.LocalCoordinates)];
                Add(slot.CellIndex, new(new(projection.EntityId, entry.TargetId, id), projection.Parts));
            }
        }

        void Add(int index, TimberbornMaterialContributor contributor)
        {
            if (!groups.TryGetValue(index, out var group)) groups.Add(index, group = new(1));
            group.Add(contributor);
        }
    }

    private readonly record struct SlotKey(uint Generation, TimberbornCellCoordinates Coordinates);

    private sealed class Entry
    {
        internal Entry(uint targetId) { TargetId = targetId; }
        internal uint TargetId { get; }
        internal uint NextSlotId { get; set; } = 1;
        internal Dictionary<SlotKey, uint> Slots { get; } = new();
        internal TimberbornMaterialProjection? Projection { get; set; }
        internal Entry Clone()
        {
            var clone = new Entry(TargetId) { NextSlotId = NextSlotId, Projection = Projection };
            foreach (var pair in Slots) clone.Slots.Add(pair.Key, pair.Value);
            return clone;
        }
    }
}
