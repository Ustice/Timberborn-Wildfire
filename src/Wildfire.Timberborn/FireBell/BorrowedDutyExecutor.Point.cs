using Timberborn.BehaviorSystem;
using Timberborn.WorkSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireBell;

// Only the opt-in trial sends a volunteer to a point without water.
// Saved walks can finish after loading with the trial disabled.
public sealed partial class BorrowedDutyExecutor
{
    internal bool TryLaunchPoint(Workplace donor, Vector3 point)
    {
        if (Phase != BorrowedDutyPhase.Idle || !CanStartDuty(donor)) return false;
        TimberbornOwnedWalker.Verify();
        _origin = _navigator.CurrentAccessOrPosition();
        if ((point - _origin).sqrMagnitude > 16 * 16 || !_field.SafeRoute(_origin, point)) return false;
        _donor = donor;
        _point = point;
        _progress.Begin();
        if (Launch(point)) return true;
        FinishPointWalk();
        return false;
    }

    private ExecutorStatus TickPoint(float hours)
    {
        if (_mortal.Dead || _mortal.ShouldDie)
        {
            _movement.Stop();
            _progress.Finish();
            return ExecutorStatus.Failure;
        }
        if (_resources.IsIndeterminate)
        {
            _movement.RejectRoute();
            return ExecutorStatus.Running;
        }

        bool restoreWalk = _restored;
        _restored = false;
        _progress.Advance(hours);
        if (_progress.Hours >= 2 || !_field.ObservationAvailable) return FinishPointWalk();
        if (Phase != BorrowedDutyPhase.Returning && ShouldReturnFromPoint()) return BeginPointReturn();

        if (restoreWalk)
        {
            _movement.Stop();
            if (!Launch(_destination)) return FinishPointWalk();
        }
        if (!_movement.RefreshIfNeeded())
            return Phase == BorrowedDutyPhase.Returning ? FinishPointWalk() : BeginPointReturn();

        var status = _movement.Tick(hours);
        if (status == ExecutorStatus.Running) return status;
        if (status == ExecutorStatus.Failure || !At(_destination)) return FinishPointWalk();
        _movement.Stop();
        if (Phase == BorrowedDutyPhase.Returning) return FinishPointWalk();
        _progress.Arrive(At(_point));
        return ExecutorStatus.Running;
    }

    private bool ShouldReturnFromPoint() =>
        _progress.CancellationRequested || !_field.Ready || _donor is null || !OnDutyAt(_donor) ||
        HasDutyConflict || Phase == BorrowedDutyPhase.AtPoint;

    private ExecutorStatus BeginPointReturn()
    {
        _movement.Stop();
        _progress.Return();
        if (!_field.TryRetreat(_navigator.CurrentAccessOrPosition(), new[] { _origin }, out var destination))
            return FinishPointWalk();
        return Launch(destination) ? ExecutorStatus.Running : FinishPointWalk();
    }

    private bool At(Vector3 destination) => _navigation.InStoppingProximity(_navigator.CurrentAccessOrPosition(), destination);

    private ExecutorStatus FinishPointWalk()
    {
        _movement.Stop();
        _progress.Finish();
        _movement.ReleasePause();
        return ExecutorStatus.Success;
    }
}
