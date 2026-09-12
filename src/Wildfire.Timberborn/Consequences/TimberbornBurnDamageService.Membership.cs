using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService
{
    // Native membership is a complete observation. Yield changes are not permission to
    // heal damage or revise an existing body's original resource accounting.
    internal bool ReconcileNativeMembership(FireGrid grid,
        IEnumerable<TimberbornBurnDamageTargetRegistration> observed)
    {
        if (_grid.HasValue && _grid.Value != grid)
            throw new ArgumentException("Native membership must use the initialized fire grid.", nameof(grid));
        var current = observed.ToDictionary(target => target.TargetKey);
        var states = new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>();
        var targets = new Dictionary<TimberbornBurnDamageTargetKey, RegisteredTarget>();
        var changed = _states.Keys.Where(key => !current.ContainsKey(key)).ToHashSet();
        foreach (var target in current.Values)
        {
            if (_registrations.TryGetValue(target.TargetKey, out var previousRegistration))
            {
                var previous = _states[target.TargetKey];
                if (previous.SpecId != target.SpecId)
                    throw new InvalidOperationException("A native identity cannot change its registered spec.");
                // Reconciliation never reprices retained bodies. Reuse their validated
                // accounting instead of calculating resource capacities for every owner.
                int[] indices = target.OwnedCells.Select(cell => grid.ToIndex(cell.X, cell.Y, cell.Z))
                    .Distinct().OrderBy(static index => index).ToArray();
                bool sameCells = previous.OwnedCellIndices.SequenceEqual(indices);
                var retainedRegistration = previousRegistration with
                {
                    OwnershipPriority = target.OwnershipPriority,
                    IsActive = true,
                    DuplicateCellCount = target.OwnedCells.Count - indices.Length,
                };
                if (!sameCells || retainedRegistration != previousRegistration) changed.Add(target.TargetKey);
                states.Add(target.TargetKey, sameCells ? previous : previous with { OwnedCellIndices = indices });
                targets.Add(target.TargetKey, retainedRegistration);
                continue;
            }
            var result = BuildState(grid, target, _dynamicDescriptorsBySpecId);
            changed.Add(target.TargetKey);
            states.Add(target.TargetKey, result.State);
            targets.Add(target.TargetKey, CreateRegistration(target, result));
        }
        if (changed.Count == 0) return false;
        PublishRegistration(grid, targets, states, changed);
        return true;
    }
}
