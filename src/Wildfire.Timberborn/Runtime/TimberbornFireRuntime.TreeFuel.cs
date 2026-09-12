using Timberborn.BlockSystem;
using System.Diagnostics;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    private readonly TimberbornVacatedFuelCells _vacatedTreeCells = new();

    private bool _nativeMembershipDirty;
    internal void NotifyNativeMembershipChanged() => _nativeMembershipDirty = true;

    internal void AttachNativeFireInputs(Func<IEnumerable<TimberbornCellSource>> observeSources,
        Action refreshDamageMembership)
    {
        var system = RequireFireSystem();
        _nativeMembershipDirty = false; // Initial import already observed the loaded world.
        system.PrepareNativeInputs = () =>
        {
            long started = Stopwatch.GetTimestamp();
            bool membershipChanged = _nativeMembershipDirty;
            if (_nativeMembershipDirty)
            {
                refreshDamageMembership();
                _nativeMembershipDirty = false;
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
        if (InitializationState != TimberbornRuntimeInitializationState.Ready || _fireSystem is null) return;
        var grid = _fireSystem.RequireInitializedGrid();
        _vacatedTreeCells.Add(TimberbornEntityComponentCells.OccupiedCoordinates(block)
            .Where(cell => TimberbornEntityComponentCells.IsInsideGrid(cell, grid))
            .Select(cell => new TimberbornCellCoordinates(cell.x, cell.y, cell.z)));
    }
}
