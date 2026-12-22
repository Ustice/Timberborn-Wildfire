using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.CharacterNavigation;
using Timberborn.EnterableSystem;
using Timberborn.Navigation;
using Timberborn.WorkSystem;
using UnityEngine;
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
    private readonly record struct Wait(Worker Worker, Vector3 Start, long Revision, BlockedApproach Site);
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

    // Timberborn offers its walk inside after the post runs out of work.
    // Deferring that walk never interrupts a worker already inside.
    internal Decision GuardIdleEntry(BehaviorAgent agent)
    {
        var worker = agent.GetComponent<Worker>();
        if (_field.ResponseEnabled && OnShift(worker) &&
            !ReferenceEquals(agent.GetComponent<Enterer>().CurrentBuilding, _gate) &&
            Blocked(worker, agent.GetComponent<Navigator>().CurrentAccessOrPosition()))
            return Decision.ReleaseNextTick();

        return ReleaseToNativeWork();
    }

    private bool Blocked(Worker worker, Vector3 start)
    {
        // The same idle walk can be offered several times per field update.
        var revision = _field.Revision;
        if (_waiting is { } wait && wait.Revision == revision &&
            ReferenceEquals(wait.Worker, worker) && wait.Start == start) return true;
        if (!_entrance || _field.EntryObstruction(start, _entrance) is not { } foot) return false;
        _waiting = new(worker, start, revision, new(null, foot));
        return true;
    }
}
