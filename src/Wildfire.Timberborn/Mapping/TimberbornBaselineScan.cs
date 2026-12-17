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

    internal void Advance(FireSimStepCoordinator.SettledMaterialRead read,
        TimberbornNativeMaterialRegistry registry, ReadOnlySpan<ushort> cells,
        ReadOnlySpan<uint> companion, ReadOnlySpan<uint> targets, ReadOnlySpan<uint> slots)
    {
        if (!read.SharesPlanesWith(_read) || !SameLayout(registry))
        {
            _registry = registry;
            _desired = registry.DesiredCells;
            _owners?.Dispose();
            _owners = _desired.GetEnumerator();
            _ownersMatch = false;
            _through = 0;
            _stopped = false;
        }
        // Progress belongs to the planes and registry. Permission to use it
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

    internal bool FullyMatched(FireSimSnapshot snapshot, TimberbornNativeMaterialRegistry registry) =>
        _ownersMatch && CheckedPrefix(snapshot, registry) == snapshot.Cells.Length;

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

    // Ignore all dynamic attributes including heat, fuel, ash and wetness.
    private const uint StaticCellMask = 0x1300u;
    private const uint StaticCompanionMask = FireSimMaterialHandoffProtocol.CompanionMaterialMask & ~0xf000u;

    internal static bool RequiresBaselineChange(TimberbornNativeMaterialRegistry registry,
        ReadOnlySpan<ushort> cells, ReadOnlySpan<uint> companion, ReadOnlySpan<uint> targets, int i)
    {
        if (targets[i] == 0)
        {
            var baseline = registry.GetBaselineDefinition(i);
            if (((cells[i] ^ baseline.PackedMaterial) & StaticCellMask) == 0 &&
                ((companion[i] ^ baseline.CompanionMaterial) & StaticCompanionMask) == 0) return false;
        }
        return !registry.DesiredCells.TryGetValue(i, out var cell) || cell.Owner is null;
    }
}
