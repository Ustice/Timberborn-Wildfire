using System.Collections.ObjectModel;
using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService
{
    private sealed record CellCoverage(IReadOnlyDictionary<int, TimberbornBurnDamageTargetKey> Owners,
        TimberbornBurnDamageRegistrationSummary Summary)
    {
        internal static readonly Lazy<CellCoverage> Empty = new(() => new(
            new ReadOnlyDictionary<int, TimberbornBurnDamageTargetKey>(new Dictionary<int, TimberbornBurnDamageTargetKey>()),
            TimberbornBurnDamageRegistrationSummary.Empty));
    }

    internal bool SharesCellCoverageWith(TimberbornBurnDamageService other) =>
        ReferenceEquals(_coverage, other._coverage);

    // Owned hits carry their original target. Only a cell query or a request
    // for overlap statistics needs the current occupant of every cell.
    // Never close over a service or its mutable damage ledger.
    private void UseVerifiedRegistration(FireGrid grid, RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> targets,
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states)
    {
        var totals = Summarize(grid, states);
        _coverage = new(() => totals.Index(targets, static (_, target) => target.Verified!.Undamaged.OwnedCellIndices));
#if WILDFIRE_VERIFY_PROJECTION
        RequireSameCoverage(totals.Index(targets, (key, _) => states[key].OwnedCellIndices), _coverage.Value);
#endif
        _grid = grid;
        _registrations = targets;
        ReplaceStates(states);
    }

#if WILDFIRE_VERIFY_PROJECTION
    private static void RequireSameCoverage(CellCoverage expected, CellCoverage actual)
    {
        if (expected.Summary != actual.Summary || expected.Owners.Count != actual.Owners.Count ||
            expected.Owners.Any(p => !actual.Owners.TryGetValue(p.Key, out var key) || key != p.Value))
            throw new InvalidOperationException("Damage ownership differs from a full registration.");
    }
#endif

    // Validate capacity and slot totals before any registration is published.
    private static RegistrationTotals Summarize(FireGrid grid,
        Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states)
    {
        var missing = new HashSet<string>(StringComparer.Ordinal);
        int capacity = 0, maximum = 0, zero = 0, slots = 0;
        foreach (var state in states.Values)
        {
            capacity = checked(capacity + state.DamageCapacity);
            maximum = Math.Max(maximum, state.DamageCapacity);
            if (state.DamageCapacity == 0) zero++;
            for (int i = 0; i < state.MissingResourceIds.Count; i++) missing.Add(state.MissingResourceIds[i]);
            slots = checked(slots + state.OwnedCellIndices.Count);
        }
        return new(Math.Min(grid.CellCount, slots), missing.Count, capacity, maximum, zero);
    }

    private readonly record struct RegistrationTotals(int CellCapacity, int Missing, int Capacity, int Maximum, int Zero)
    {
        internal CellCoverage Index(RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget> targets,
            Func<TimberbornBurnDamageTargetKey, RegisteredTarget, IReadOnlyList<int>> footprint)
        {
            // Trees and tall buildings contribute several cells. Size by footprint
            // before filling the map to avoid resizing it during every rebuild.
            var owners = new Dictionary<int, TimberbornBurnDamageTargetKey>(CellCapacity);
            var overlaps = new HashSet<int>();
            int duplicates = 0, unknown = 0;
            foreach (var pair in targets)
            {
                duplicates = checked(duplicates + pair.Value.DuplicateCellCount);
                if (pair.Value.IsUnknownSpec) unknown++;
                if (!pair.Value.IsActive) continue;
                var cells = footprint(pair.Key, pair.Value);
                for (int i = 0; i < cells.Count; i++)
                {
                    int cell = cells[i];
                    if (owners.TryAdd(cell, pair.Key)) continue;
                    overlaps.Add(cell);
                    var incumbent = owners[cell];
                    int priority = pair.Value.OwnershipPriority.CompareTo(targets[incumbent].OwnershipPriority);
                    if (priority > 0 || priority == 0 && string.CompareOrdinal(pair.Key.StableId, incumbent.StableId) < 0)
                        owners[cell] = pair.Key;
                }
            }
            TimberbornBurnDamageRegistrationSummary summary = new(
                TargetCount: targets.Count,
                OwnedCellCount: owners.Count,
                DuplicateOwnedCellCount: duplicates,
                OverlappingCellCount: overlaps.Count,
                UnknownSpecCount: unknown,
                MissingResourceCount: Missing,
                TotalDamageCapacity: Capacity,
                MaxDamageCapacity: Maximum,
                ZeroCapacityTargetCount: Zero);
            return new(new ReadOnlyDictionary<int, TimberbornBurnDamageTargetKey>(owners), summary);
        }
    }
}
