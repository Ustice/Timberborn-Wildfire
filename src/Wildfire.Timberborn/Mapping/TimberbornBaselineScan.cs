using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

// Check the last desired material against the completed field in bounded slices.
// No native reads or handoff decisions here. The guarded tick must still prove
// the layout is current before using a result, even when all cells matched.
internal sealed class TimberbornBaselineScan
{
    private const int CellsPerUpdate = 65536;
    private const int OwnersPerUpdate = 1024;
    private IEnumerator<KeyValuePair<int, TimberbornResolvedMaterialCell>>? _owners;
    private bool _ownersMatch;
    private FireSimStepCoordinator.SettledMaterialRead? _read;
    private TimberbornNativeMaterialRegistry? _registry;
    private IReadOnlyDictionary<int, TimberbornResolvedMaterialCell>? _desired;
    private int _through;
    private bool _stopped;
#if WILDFIRE_STAGE_TRACE
    internal long CheckedCells { get; private set; }
#endif

    private sealed record PendingHandoff(FireSimStepCoordinator.StationarySequence Before,
        TimberbornNativeMaterialRegistry Registry, FireSimMaterialHandoffBatch Batch)
    {
        private readonly IReadOnlyDictionary<int, TimberbornResolvedMaterialCell> _desired = Registry.DesiredCells;

        internal bool Matches(FireSimStepCoordinator.SettledMaterialRead read, TimberbornNativeMaterialRegistry registry) =>
            ReferenceEquals(registry, Registry) && ReferenceEquals(_desired, registry.DesiredCells) &&
            read.AppliedWhileCold(Before, Batch);
    }

    private PendingHandoff? _pending;

    // Only the guarded whole-world planner can offer this proof. Bound even
    // the sparse check to one update. Large transfers take the usual slices.
    internal void ExpectHandoff(FireSimStepCoordinator.StationarySequence before,
        TimberbornNativeMaterialRegistry registry, FireSimMaterialHandoffBatch batch) =>
        _pending = batch.Requests.Count <= OwnersPerUpdate ? new(before, registry, batch) : null;

    internal void Advance(FireSimStepCoordinator.SettledMaterialRead read,
        TimberbornNativeMaterialRegistry registry, ReadOnlySpan<ushort> cells,
        ReadOnlySpan<uint> companion, ReadOnlySpan<uint> targets, ReadOnlySpan<uint> slots)
    {
        var handoff = _pending;
        _pending = null;
        // Both the dense comparison and the owner walk ignore dynamic fields.
        // Keep their progress only while every input they inspect still matches.
        if (!read.SharesBaselineWith(_read) || !SameLayout(registry))
        {
            bool matched = handoff is not null && handoff.Matches(read, registry) &&
                RequestsMatch(handoff.Batch, registry, cells, companion, targets, slots);
#if WILDFIRE_AUDIT_FIELD_DELTAS
            if (matched)
            {
                AuditBaseline(registry, cells, companion, targets, slots);
                AuditedHandoffs++;
            }
#endif
            _registry = registry;
            _desired = registry.DesiredCells;
            _owners?.Dispose();
            _owners = matched ? null : _desired.GetEnumerator();
            _ownersMatch = _stopped = matched;
            _through = matched ? cells.Length : 0;
        }
#if WILDFIRE_AUDIT_FIELD_DELTAS
        else if (!read.SharesPlanesWith(_read) && _ownersMatch && _through == cells.Length)
        {
            AuditBaseline(registry, cells, companion, targets, slots);
            AuditedBaselines++;
        }
#endif
        // Progress belongs to the baseline and registry. Permission to use it
        // belongs only to the exact snapshot observed on this update.
        _read = read;
        if (_owners is { } pending)
        {
            bool? matched = CheckOwners(pending, targets, slots);
            if (matched.HasValue)
            {
                _ownersMatch = matched.Value;
                pending.Dispose();
                _owners = null;
            }
        }
        if (_stopped) return;
        int end = _through + Math.Min(CellsPerUpdate, cells.Length - _through);
#if WILDFIRE_STAGE_TRACE
        int start = _through;
#endif
        for (; _through < end; _through++)
        {
            if (!RequiresBaselineChange(registry, cells, companion, targets, _through)) continue;
            // The synchronous pass must include the first potential removal.
            _stopped = true;
            break;
        }
        _stopped |= _through == cells.Length;
#if WILDFIRE_STAGE_TRACE
        CheckedCells += _through - start + (_through < end ? 1 : 0);
#endif
    }

#if WILDFIRE_AUDIT_FIELD_DELTAS
    private static void AuditBaseline(TimberbornNativeMaterialRegistry registry, ReadOnlySpan<ushort> cells,
        ReadOnlySpan<uint> companion, ReadOnlySpan<uint> targets, ReadOnlySpan<uint> slots)
    {
        for (int i = 0; i < cells.Length; i++)
            if (RequiresBaselineChange(registry, cells, companion, targets, i))
                throw new InvalidOperationException("Material baseline differs from full scan.");
        using var owners = registry.DesiredCells.GetEnumerator();
        bool? match;
        do { match = CheckOwners(owners, targets, slots); } while (match is null);
        if (!match.Value) throw new InvalidOperationException("Material owner differs from full scan.");
    }

    internal int AuditedBaselines { get; private set; }
    internal int AuditedHandoffs { get; private set; }
#endif

    // Only the transfer cells could have changed owner or static material.
    // Wetness from the same step never participates in a baseline comparison.
    private static bool RequestsMatch(FireSimMaterialHandoffBatch plan, TimberbornNativeMaterialRegistry registry,
        ReadOnlySpan<ushort> cells, ReadOnlySpan<uint> companion, ReadOnlySpan<uint> targets, ReadOnlySpan<uint> slots)
    {
        foreach (var request in plan.Requests)
        {
            int i = request.CellIndex;
            if (registry.DesiredCells.TryGetValue(i, out var entry) && entry.Owner is { } owner)
            {
                if (targets[i] != owner.TargetId || slots[i] != owner.SlotId) return false;
            }
            else if (RequiresBaselineChange(registry, cells, companion, targets, i)) return false;
        }
        return true;
    }

    // The dense pass detects old owners that should disappear. This pass
    // also catches missing owners and swaps between slots of the same body.
    private static bool? CheckOwners(IEnumerator<KeyValuePair<int, TimberbornResolvedMaterialCell>> owners,
        ReadOnlySpan<uint> targets, ReadOnlySpan<uint> slots)
    {
        for (int i = 0; i < OwnersPerUpdate; i++)
        {
            if (!owners.MoveNext()) return true;
            var pair = owners.Current;
            if (pair.Value.Owner is { } owner &&
                (targets[pair.Key] != owner.TargetId || slots[pair.Key] != owner.SlotId)) return false;
        }
        return null; // Resume on the next rendered frame.
    }

    internal bool TryKeepBuildingSlots(MaterialLayoutUpdates updates, TimberbornNativeMaterialRegistry prior,
        TimberbornNativeMaterialRegistry next, FireSimSnapshot snapshot)
    {
        if (!updates.KeepsBuildingSlots(prior, next, snapshot)) return false;

        // Stock can change a building's desired fuel without changing the
        // baseline or any owner. Carry only a completed scan. Advance still
        // starts over if the field changes or this plan is never published.
        if (FullyMatched(snapshot, prior))
        {
            _registry = next;
            _desired = next.DesiredCells;
        }
        return true;
    }

    internal bool FullyMatched(FireSimSnapshot snapshot, TimberbornNativeMaterialRegistry registry) =>
        _ownersMatch && CheckedPrefix(snapshot, registry) == snapshot.Cells.Length;

    // Only a complete baseline and owner match rules out a stale or missing
    // slot outside the footprints touched by the next native observation.
    internal IReadOnlyCollection<int>? ChangedFootprints(FireSimSnapshot snapshot,
        TimberbornNativeMaterialRegistry current) =>
        _registry is { } prior && FullyMatched(snapshot, prior) ? current.ChangedFootprintsFrom(prior) : null;

    private bool SameLayout(TimberbornNativeMaterialRegistry registry) =>
        ReferenceEquals(registry, _registry) && ReferenceEquals(registry.DesiredCells, _desired);

    internal int CheckedPrefix(FireSimSnapshot snapshot, TimberbornNativeMaterialRegistry registry) =>
        SameLayout(registry) && _read?.Matches(snapshot) == true ? _through : 0;

    internal int AvailablePrefix(FireSimSnapshot snapshot) =>
        _registry is null ? 0 : CheckedPrefix(snapshot, _registry);

    // The read is exact even when the guarded native capture builds a different
    // registry. Every checked cell either matched its old static baseline or was
    // covered by a desired owner. Recheck both kinds of exceptions. New owners
    // are always handled by the planner's separate sparse pass.
    internal int AppendPrefixChanges(FireSimSnapshot snapshot, TimberbornNativeMaterialRegistry current,
        List<int> changes)
    {
        if (_registry is null || _registry.Grid != current.Grid) return 0;
        int end = AvailablePrefix(snapshot);
        if (end == 0 || SameLayout(current)) return end;

        var before = _registry.BaselineCodes;
        var after = current.BaselineCodes;
        if (before != after)
        {
            for (int i = 0; i < end; i++)
                if (before[i] != after[i] &&
                    RequiresBaselineChange(current, snapshot.Cells, snapshot.CompanionFields, snapshot.TargetIds, i))
                    changes.Add(i);
        }

        if (!ReferenceEquals(_desired, current.DesiredCells))
        {
            foreach (var pair in _registry.DesiredCells)
            {
                int i = pair.Key;
                // Changed baselines were checked above, including removals.
                if (i < end && before[i] == after[i] && pair.Value.Owner is not null &&
                    RequiresBaselineChange(current, snapshot.Cells, snapshot.CompanionFields, snapshot.TargetIds, i))
                    changes.Add(i);
            }
        }
        return end;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool RequiresBaselineChange(TimberbornNativeMaterialRegistry registry,
        ReadOnlySpan<ushort> cells, ReadOnlySpan<uint> companion, ReadOnlySpan<uint> targets, int i)
    {
        if (targets[i] == 0 && registry.Baseline.MatchesStaticMaterial(i, cells[i], companion[i])) return false;
        return !registry.DesiredCells.TryGetValue(i, out var cell) || cell.Owner is null;
    }
}
