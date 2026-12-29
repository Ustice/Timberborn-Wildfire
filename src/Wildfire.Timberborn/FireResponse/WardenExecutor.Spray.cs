using Timberborn.BehaviorSystem;
using Timberborn.CharacterNavigation;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.FireResponse;

public sealed partial class WardenExecutor
{
    // Only this trip's successful inventory commit can launch a visual stream.
    // A saved return has no pending water application to replay.
    internal Vector3? AppliedAt { get; private set; }
    internal bool AppliedFoam { get; private set; }
    internal uint SprayNumber { get; private set; }
    internal Vector3? AimPoint => _sortie.IsAiming &&
        _equipment.Loaded && _targets.TryCenter(_target.CellIndex, out var point) ? point : null;

    private ExecutorStatus WaitForSpray()
    {
        if (!CanSpray(out _)) return Retreat(WardenResponseReason.TargetUnavailable, "Target no longer eligible");
        Status = _sortie.AwaitingApplication ? "Applying water" : "Preparing spray";
        return ExecutorStatus.Running;
    }

    private bool KeepLoadedApproach()
    {
        if (Phase == WardenPhase.Fetching || !_equipment.Loaded ||
            _station is null || _station.Access.Accesses.Count == 0) return false;
        Vector3? standing = Phase == WardenPhase.Approaching ? null : Transform.position;
        int next = _targets.ReplacementAtApproach(_station.Access.Accesses[0], _target, standing);
        if (next < 0) return false;
        _target = _target with { CellIndex = next };
        return true;
    }

    private ExecutorStatus LostTarget()
    {
        if (_sortie.IsAiming && _equipment.Loaded && _station is not null && _station.Access.Accesses.Count > 0)
        {
            var next = _targets.RedirectFromStop(Transform.position, _target, _station.Access.Accesses[0], _approaches);
            if (next.Reason == WardenResponseReason.None)
            {
                // A restored aim can still own a paused native walk.
                _movement.Stop();
                return StartFollowUp(next);
            }
        }
        return Retreat(WardenResponseReason.TargetGone, "Fire no longer burning");
    }

    // Only search after the new field is available, never inside the
    // resource commit. The next approach has the same checks as a fresh trip.
    private ExecutorStatus ContinueAfterFoam()
    {
        if (!_equipment.Loaded || _equipment.Primed || _station is null || _station.Access.Accesses.Count == 0)
            return Retreat(WardenResponseReason.Interrupted, "Cannot continue with water");
        // The first stop may already cover a second flame. Keep the normal
        // wind-up and receipt, but do not send the worker on a needless walk.
        if (KeepLoadedApproach())
        {
            _sortie.Begin(alreadyLoaded: true);
            _sortie.Arrived(physicallyAtApproach: true);
            ResponseReason = WardenResponseReason.None;
            Status = "Preparing spray";
            return ExecutorStatus.Running;
        }
        var dispatch = _targets.FindTarget(_navigator.CurrentAccessOrPosition(), _station.Access.Accesses[0], _approaches);
        if (dispatch.Reason != WardenResponseReason.None)
            return Retreat(dispatch.Reason, "No eligible follow-up target");
        return StartFollowUp(dispatch);
    }

    private ExecutorStatus StartFollowUp(WardenDispatch dispatch)
    {
        _target = dispatch.Target;
        _sortie.Begin(alreadyLoaded: true);
        if (!BeginApproach(dispatch.Route))
            return Retreat(WardenResponseReason.UnsafeRoute, "Follow-up approach unsafe");
        ResponseReason = WardenResponseReason.None;
        Status = "Carrying remaining water to fire";
        return ExecutorStatus.Running;
    }

    // A worker standing on a flag can have a navigation access one tile away.
    // Spray from the worker's position. Keep access coordinates for station visits.
    private bool CanSpray(out Vector3 target)
    {
        var position = Transform.position;
        return _targets.TryCenter(_target.CellIndex, out target) && _equipment.Loaded &&
            _field.AtSafeEndpoint(position, _target.Approach) && WardenTargetSelector.InReach(target, position) &&
            _field.ClearDrop(target, _target.Approach) &&
            _field.CanSuppress(_target.CellIndex);
    }

    bool INativeWaterApplicationProducer.TryPrepareApplication(out FireSimChange input, out Action commit) =>
        TryPrepareApplication(out input, out commit);

    internal bool TryPrepareApplication(out FireSimChange input, out Action commit)
    {
        input = default;
        commit = null!;
        if (!OwnsPendingSpray || !_equipment.Loaded || !_field.Ready ||
            !IsAssignedToActiveStation || _mortal.Dead || _mortal.ShouldDie || _needs.AnyNeedIsInCriticalState() ||
            !CanSpray(out var target)) return false;
        input = new FireSimChange(_target.CellIndex, AddWater: 3);
        commit = PrepareDischarge(_target.CellIndex, target, _equipment.Primed);
        return true;
    }

    private bool OwnsPendingSpray => _sortie.AwaitingApplication && _behaviorManager.IsRunningExecutor<WardenExecutor>();

    private Action PrepareDischarge(int cell, Vector3 target, bool foam) => () =>
    {
        // The simulation has swapped buffers. Check the original intent,
        // never the new fire field (the spray may just have extinguished it).
        if (!OwnsPendingSpray || _target.CellIndex != cell)
            throw new InvalidOperationException("Warden lost ownership of the prepared spray.");
        _equipment.Discharge(foam);
        _sortie.Applied(foam);
        (_approaches ??= new()).RecordSpray(cell, _field.Revision);
        AppliedAt = target;
        AppliedFoam = foam;
        SprayNumber++;
        ResponseReason = WardenResponseReason.Applied;
        // Save the verified stop until the next actor tick. That tick plans
        // the return or foam follow-up from the current native access.
        _route = new(_field.Revision, _target.Approach, null);
        Status = foam ? "Foam applied" : "Water applied";
    };
}
