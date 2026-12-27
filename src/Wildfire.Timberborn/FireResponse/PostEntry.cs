using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.CharacterNavigation;
using Timberborn.EnterableSystem;
using Timberborn.Navigation;
using Timberborn.NeedSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.FireResponse;

// Releasing an idle worker immediately lets Timberborn walk them inside,
// even when a job was just refused because the same road was unsafe.
internal sealed class PostEntry
{
    private readonly FireSafetyField _field;
    private readonly Workplace _post;
    private readonly Enterable _gate;
    private readonly Accessible _entrance;
    private readonly record struct Wait(Worker Worker, Vector3 Start, Vector3 Position, long Revision, BlockedApproach Site);
    private Wait? _waiting;

    internal PostEntry(FireSafetyField field, Workplace post)
    {
        _field = field;
        _post = post;
        _gate = post.GetComponent<Enterable>();
        _entrance = post.GetComponent<BuildingAccessible>().Accessible;
    }

    // A need or shift change may interrupt the wait without another
    // workplace decision. Give the notice one field update of grace.
    internal BlockedApproach? Obstruction =>
        _waiting is { } wait && OnShift(wait.Worker) && _field.Revision - wait.Revision <= 1
            ? wait.Site : null;

    private bool OnShift(Worker worker) => worker && ResponseWorkplace.OnShiftAt(worker, _post);

    internal void Clear() => _waiting = null;

    internal Decision ReleaseToNativeWork()
    {
        Clear();
        return Decision.ReleaseNow();
    }

    // Only after the post runs out of work, before a native walk inside.
    // Never interrupt a walk or displace someone already at their post.
    internal Decision GuardIdleEntry(BehaviorAgent agent)
    {
        var worker = agent.GetComponent<Worker>();
        if (!_field.ResponseEnabled || !OnShift(worker)) return ReleaseToNativeWork();
        var enterer = agent.GetComponent<Enterer>();
        if (ReferenceEquals(enterer.CurrentBuilding, _gate)) return ReleaseToNativeWork();

        // Only plan once if the same idle walk is offered again this step.
        var start = agent.GetComponent<Navigator>().CurrentAccessOrPosition();
        var position = agent.Transform.position;
        var revision = _field.Revision;
        if (_waiting is { } wait && wait.Revision == revision &&
            ReferenceEquals(wait.Worker, worker) && wait.Start == start && wait.Position == position)
            return Decision.ReleaseNextTick();
        if (!_entrance || _field.EntryObstruction(start, position, _entrance) is not { } foot)
            return ReleaseToNativeWork();

        _waiting = new(worker, start, position, revision, new(null, foot));

        // When a short escape is unavailable, defer only on safe ground.
        if (agent.GetComponent<NeedManager>().AnyNeedIsInCriticalState() ||
            _field.WaitingSpot(position, enterer.IsInside ? start : null) is not { } target)
            return _field.SafePosition(position) ? Decision.ReleaseNextTick() : ReleaseToNativeWork();
        if (revision != _field.Revision || _field.AtSafeEndpoint(position, target))
            return Decision.ReleaseNextTick();
        return MoveToWait(agent, target);
    }

    private Decision MoveToWait(BehaviorAgent agent, Vector3 target)
    {
        // Check the actual exit corners, which may differ from the route
        // preview. The native executor owns movement and saves after launch.
        TimberbornOwnedWalker.Verify();
        using var movement = TimberbornFireWalk.Create(agent, _field, static () => FireWalkMode.Escape);
        if (!movement.Launch(target))
        {
            movement.ReleasePause();
            return Decision.ReleaseNextTick();
        }
        return agent.GetComponent<Walker>().Stopped()
            ? Decision.ReleaseNextTick()
            : Decision.ReleaseWhenFinished(agent.GetComponent<WalkToPositionExecutor>());
    }
}
