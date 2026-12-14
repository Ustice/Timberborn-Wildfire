using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

// Only the dense, read-only part of material reconciliation can be done early.
// Native eligibility, changes in stock, sparse owners, water and all handoff
// decisions still use the current guarded read on the actual fire tick.
internal sealed class TimberbornBaselineScan
{
    private const int CellsPerUpdate = 65536;
    private FireSimStepCoordinator.SettledMaterialRead? _read;
    private TimberbornNativeMaterialRegistry? _registry;
    private IReadOnlyDictionary<int, TimberbornResolvedMaterialCell>? _desired;
    private int _through;
    private bool _stopped;

    internal void Advance(FireSimStepCoordinator.SettledMaterialRead read,
        TimberbornNativeMaterialRegistry registry, ReadOnlySpan<ushort> cells,
        ReadOnlySpan<uint> companion, ReadOnlySpan<uint> targets)
    {
        if (!ReferenceEquals(read, _read) || !SameLayout(registry))
        {
            _read = read;
            _registry = registry;
            _desired = registry.DesiredCells;
            _through = 0;
            _stopped = false;
        }
        if (_stopped) return;
        int end = _through + Math.Min(CellsPerUpdate, cells.Length - _through);
        for (; _through < end; _through++)
        {
            if (!RequiresBaselineChange(registry, cells, companion, targets, _through)) continue;
            // The synchronous pass must include the first potential removal.
            _stopped = true;
            return;
        }
        _stopped = _through == cells.Length;
    }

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
