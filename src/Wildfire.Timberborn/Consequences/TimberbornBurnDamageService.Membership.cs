using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornBurnDamageService
{
    // Native membership is a complete observation. Yield changes are not permission to
    // heal damage or revise an existing body's original resource accounting.
    internal bool ReconcileNativeMembership(FireGrid grid,
        IEnumerable<TimberbornBurnDamageTargetRegistration> observed)
    {
        ValidateMembershipGrid(grid);
        var current = observed.ToDictionary(target => target.TargetKey);
        var states = new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>();
        var targets = new RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget>();
        var changed = _states.Keys.Where(key => !current.ContainsKey(key)).ToHashSet();
        foreach (var target in current.Values)
        {
            var result = ObserveMembership(grid, target);
            if (result.Changed) changed.Add(target.TargetKey);
            states.Add(target.TargetKey, result.State);
            targets.Add(target.TargetKey, result.Registration);
        }
        if (changed.Count == 0) return false;
        PublishRegistration(grid, targets, states, changed);
        return true;
    }

    // Every affected key is explicitly supplied by native lifecycle identity. Absence
    // retires only those keys; owners outside the observation retain their exact state.
    internal bool ReconcileNativeChanges(FireGrid grid,
        IReadOnlyCollection<TimberbornBurnDamageTargetKey> affectedKeys,
        IEnumerable<TimberbornBurnDamageTargetRegistration> observed)
    {
        ValidateMembershipGrid(grid);
        var affected = affectedKeys.ToHashSet();
        var current = observed.ToDictionary(target => target.TargetKey);
        if (current.Keys.Any(key => !affected.Contains(key)))
            throw new ArgumentException("A partial native observation contains an owner outside its affected identities.", nameof(observed));
        var removed = affected.Where(key => _states.ContainsKey(key) && !current.ContainsKey(key)).ToArray();
        var updated = current.Values.Select(target => (target.TargetKey, Result: ObserveMembership(grid, target)))
            .Where(item => item.Result.Changed).ToArray();
        if (removed.Length == 0 && updated.Length == 0) return false;

        // All observations validate before publication or deletion of a retained owner.
        var states = new Dictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState>(_states);
        var targets = new RegistryMap<TimberbornBurnDamageTargetKey, RegisteredTarget>(_registrations);
        foreach (var key in removed) { states.Remove(key); targets.Remove(key, out _); }
        foreach (var item in updated)
        {
            states[item.TargetKey] = item.Result.State;
            targets[item.TargetKey] = item.Result.Registration;
        }
        PublishRegistration(grid, targets, states, removed.Concat(updated.Select(item => item.TargetKey)).ToArray());
        return true;
    }

    private void ValidateMembershipGrid(FireGrid grid)
    {
        if (_grid.HasValue && _grid.Value != grid)
            throw new ArgumentException("Native membership must use the initialized fire grid.", nameof(grid));
    }

    private (TimberbornBurnDamageTargetState State, RegisteredTarget Registration, bool Changed)
        ObserveMembership(FireGrid grid, TimberbornBurnDamageTargetRegistration target)
    {
        if (!_registrations.TryGetValue(target.TargetKey, out var previousRegistration))
        {
            var result = BuildState(grid, target, _dynamicDescriptorsBySpecId);
            return (result.State, CreateRegistration(target, result), true);
        }
        var previous = _states[target.TargetKey];
        if (previous.SpecId != target.SpecId)
            throw new InvalidOperationException("A native identity cannot change its registered spec.");
        // Retained bodies keep their validated original cost, capacity and damage.
        int[] indices = target.OwnedCells.Select(cell => grid.ToIndex(cell.X, cell.Y, cell.Z))
            .Distinct().OrderBy(static index => index).ToArray();
        bool sameCells = previous.OwnedCellIndices.SequenceEqual(indices);
        var registration = previousRegistration with
        {
            OwnershipPriority = target.OwnershipPriority,
            IsActive = true,
            DuplicateCellCount = target.OwnedCells.Count - indices.Length,
        };
        return (sameCells ? previous : previous with { OwnedCellIndices = indices }, registration,
            !sameCells || registration != previousRegistration);
    }
}
