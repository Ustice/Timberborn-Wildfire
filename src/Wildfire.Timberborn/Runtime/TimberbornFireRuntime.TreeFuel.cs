using Timberborn.BlockSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly TimberbornVacatedFuelCells _vacatedTreeCells = new();

    private HashSet<Guid> _changedNativeEntities = new();
    internal void NotifyNativeMembershipChanged(Guid entityId, bool deleted = false)
    {
        if (entityId == Guid.Empty) throw new ArgumentException("Native membership requires a persistent entity identity.", nameof(entityId));
        if (deleted) _gpuFieldRenderer.Scorch.Remove(entityId);
        _changedNativeEntities.Add(entityId);
    }

    internal void AttachNativeFireInputs(Func<IEnumerable<TimberbornCellSource>> observeSources,
        Action<IReadOnlyCollection<Guid>> refreshDamageMembership)
    {
        var system = RequireFireSystem();
        _changedNativeEntities.Clear(); // Initial import already observed the loaded world.
        system.PrepareNativeInputs = () =>
        {
            long started = StepClock.Now;
            bool membershipChanged = _changedNativeEntities.Count > 0;
            if (membershipChanged)
            {
                var pending = _changedNativeEntities;
                _changedNativeEntities = new();
                try { refreshDamageMembership(pending); }
                catch { _changedNativeEntities.UnionWith(pending); throw; }
            }
            long membershipAt = StepClock.Now;
            bool retired = _vacatedTreeCells.HasPending;
            if (retired)
                _vacatedTreeCells.Flush(system.RequireInitializedGrid(), observeSources(), system);
            long retirementAt = StepClock.Now;
            _fertilizerCleanup.Prepare(system, _ashFieldService);
            PreparingFireTick?.Invoke(system);
            long completed = StepClock.Now;
            _logSink.StepInfo(
                $"wildfire_native_inputs_profile tick={(system.LastTick ?? 0) + 1} membership={membershipChanged} " +
                $"retirement={retired} membership_ms={StepClock.FormatMs(started, membershipAt)} " +
                $"retirement_ms={StepClock.FormatMs(membershipAt, retirementAt)} " +
                $"ignition_ms={StepClock.FormatMs(retirementAt, completed)}");
        };
    }

    internal void QueueVacatedTreeCells(BlockObject block)
    {
        if (_ownedSession is not null) return;
        if (InitializationState != TimberbornRuntimeInitializationState.Ready || _fireSystem is null) return;
        var grid = _fireSystem.RequireInitializedGrid();
        _vacatedTreeCells.Add(TimberbornEntityComponentCells.OccupiedCoordinates(block)
            .Where(cell => TimberbornEntityComponentCells.IsInsideGrid(cell, grid))
            .Select(cell => new TimberbornCellCoordinates(cell.x, cell.y, cell.z)));
    }
}
