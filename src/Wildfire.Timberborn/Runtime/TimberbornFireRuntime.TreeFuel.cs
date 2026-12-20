using Timberborn.WaterSystem;
using Timberborn.BlockSystem;
using System.Diagnostics;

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

    internal void AttachNativeFireInputs(IThreadSafeWaterMap water, Func<IEnumerable<TimberbornCellSource>> observeSources,
        Action<IReadOnlyCollection<Guid>> refreshDamageMembership)
    {
        var system = RequireFireSystem();
        _changedNativeEntities.Clear(); // Initial import already observed the loaded world.
        system.PrepareNativeInputs = () =>
        {
            long started = Stopwatch.GetTimestamp();
            ClearSiteAsh(water);
            bool membershipChanged = _changedNativeEntities.Count > 0;
            if (membershipChanged)
            {
                var pending = _changedNativeEntities;
                _changedNativeEntities = new();
                try { refreshDamageMembership(pending); }
                catch { _changedNativeEntities.UnionWith(pending); throw; }
            }
            long membershipAt = Stopwatch.GetTimestamp();
            bool retired = _vacatedTreeCells.HasPending;
            if (_vacatedTreeCells.HasPending)
                _vacatedTreeCells.Flush(system.RequireInitializedGrid(), observeSources(), system);
            long retirementAt = Stopwatch.GetTimestamp();
            PreparingFireTick?.Invoke(system);
            long completed = Stopwatch.GetTimestamp();
            double milliseconds = 1000d / Stopwatch.Frequency;
            _logSink.Info(FormattableString.Invariant(
                $"wildfire_native_inputs_profile tick={(system.LastTick ?? 0) + 1} membership={membershipChanged} retirement={retired} membership_ms={(membershipAt - started) * milliseconds:F3} retirement_ms={(retirementAt - membershipAt) * milliseconds:F3} ignition_ms={(completed - retirementAt) * milliseconds:F3}"));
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
