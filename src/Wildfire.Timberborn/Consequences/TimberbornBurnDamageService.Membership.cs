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
            var registration = target;
            if (_registrations.TryGetValue(target.TargetKey, out var previousRegistration))
            {
                if (_states[target.TargetKey].SpecId != target.SpecId)
                    throw new InvalidOperationException("A native identity cannot change its registered spec.");
                registration = new(target.TargetKey, target.SpecId, target.OwnedCells,
                    target.OwnershipPriority, previousRegistration.Descriptor);
            }
            var result = BuildState(grid, registration, _dynamicDescriptorsBySpecId);
            var state = result.State;
            var registered = CreateRegistration(registration, result);
            if (_states.TryGetValue(target.TargetKey, out var previous))
            {
                state = state with { DamageTaken = previous.DamageTaken, LastDamagedTick = previous.LastDamagedTick };
                if (previous.OwnedCellIndices.SequenceEqual(state.OwnedCellIndices) &&
                    previousRegistration == registered)
                    state = previous;
                else changed.Add(target.TargetKey);
            }
            else changed.Add(target.TargetKey);
            states.Add(target.TargetKey, state);
            targets.Add(target.TargetKey, registered);
        }
        if (changed.Count == 0) return false;
        PublishRegistration(grid, targets, states, changed);
        return true;
    }
}
