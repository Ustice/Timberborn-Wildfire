using Timberborn.BehaviorSystem;
using Timberborn.CharacterNavigation;
using Timberborn.Navigation;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireResponse;

public sealed partial class WardenExecutor
{
    private bool RestartWalk()
    {
        // Even a stationary Warden can inherit a paused native path.
        _movement.Stop();
        return Phase switch
        {
            WardenPhase.Fetching => WalkToRefill(_route.End),
            WardenPhase.Approaching => PlanApproach(),
            // Retreat already planned this route. A saved return must replan first.
            WardenPhase.Returning => LaunchRoute(escaping: true),
            _ => true
        };
    }

    private bool WalkToRefill(Vector3 entrance)
    {
        _route = new(_field.Revision, entrance, null);
        return LaunchRoute(escaping: false);
    }

    // A retreat already has a checked destination and may include a bend.
    // Launch the current leg without replacing the saved final destination.
    private bool LaunchRoute(bool escaping) =>
        _field.SafeRoute(_navigator.CurrentAccessOrPosition(), _route.Current, escaping) &&
        _movement.Launch(_route.Current);

    private bool PlanApproach() =>
        _equipment.Loaded &&
        _field.TryPlanDelivery(_navigator.CurrentAccessOrPosition(), _target.Approach, out _route) &&
        _movement.Launch(_route.Current);

    // One new search per changed observation. A bend cannot reset the
    // sortie timeout, spend the load or satisfy arrival at the spray site.
    private ExecutorStatus RerouteOrRetreat()
    {
        if (Phase == WardenPhase.Approaching && _equipment.Loaded && _field.Revision != _route.Revision)
        {
            _movement.Stop();
            if (PlanApproach()) return ExecutorStatus.Running;
        }
        return Retreat(WardenResponseReason.UnsafeRoute, "Installed route became unsafe");
    }

    // A loaded Warden starts from the point just checked. Refilling and
    // restoring a save always require a new plan from the actual position.
    private bool BeginApproach(DeliveryRoute approach)
    {
        if (approach.Revision != _field.Revision) return PlanApproach();
        _route = approach;
        return _equipment.Loaded && _movement.Launch(_route.Current);
    }

    private ExecutorStatus FollowRoute(float hours)
    {
        if (!_movement.RefreshIfNeeded()) return RerouteOrRetreat();
        var walkStatus = _movement.Tick(hours);
        if (walkStatus == ExecutorStatus.Running) return walkStatus;
        if (_route.Via.HasValue) return ContinueAtWaypoint(walkStatus);

        // The nozzle must reach the firing position. A station visit can
        // use the worker's navigation access at the building entrance.
        bool approaching = Phase == WardenPhase.Approaching;
        bool arrived = approaching ? _field.AtSafeEndpoint(Transform.position, _target.Approach) : At(_route.End);
        if (walkStatus == ExecutorStatus.Failure || !arrived)
        {
            if (approaching)
            {
                (_approaches ??= new()).Reject(_route.End, _field.Revision);
                Debug.Log($"wildfire_warden_approach_interrupted cell={_target.CellIndex} status={walkStatus} " +
                    $"destination={_route.End} position={Transform.position} access={_navigator.CurrentAccessOrPosition()}");
            }
            return Retreat(WardenResponseReason.Interrupted, "Route interrupted before arrival");
        }

        if (Phase == WardenPhase.Fetching) return FillAtStation();
        if (approaching)
        {
            _sortie.Arrived(arrived);
            return ExecutorStatus.Running;
        }
        return FinishReturn();
    }

    private ExecutorStatus ContinueAtWaypoint(ExecutorStatus walkStatus)
    {
        if (walkStatus == ExecutorStatus.Failure || !_field.AtSafeEndpoint(Transform.position, _route.Current))
            return Retreat(WardenResponseReason.Interrupted, "Did not reach safe waypoint");
        _movement.Stop();
        _route = _route.Next();
        if (!_field.SafeRoute(_navigator.CurrentAccessOrPosition(), _route.Current))
            return RerouteOrRetreat();
        return _movement.Launch(_route.Current) ? ExecutorStatus.Running :
            Retreat(WardenResponseReason.UnsafeRoute, "Approach interrupted");
    }

    private bool At(Vector3 destination) =>
        _navigation.InStoppingProximity(_navigator.CurrentAccessOrPosition(), destination);
}
