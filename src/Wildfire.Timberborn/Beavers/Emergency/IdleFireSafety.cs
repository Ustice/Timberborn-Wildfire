using UnityEngine;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.CharacterControlSystem;
using Timberborn.Characters;
using Timberborn.EnterableSystem;
using Timberborn.EntitySystem;
using Timberborn.TickSystem;
using Timberborn.WalkingSystem;
using Timberborn.Wandering;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Beavers.Emergency;

// Inspect the native decision before WalkerMover can take its first step.
// Always give ownership back to Timberborn, including on save and reload.
public sealed class IdleWander : RootBehavior, IPostInitializableEntity
{
    private IdleFireSafety _safety = null!;
    private WanderRootBehavior _wander = null!;
    private static bool _reported;

    public void PostInitializeEntity()
    {
        _wander = GetComponent<WanderRootBehavior>();
        _safety = GetComponent<IdleFireSafety>();
        try
        {
            _ = NativeWalkProgress.Instance;
            if (TimberbornAdultRecoveryRoots.TryInsertBeforeWander(GetComponent<BehaviorManager>(), this, _wander))
                _safety.Activate();
        }
        catch (InvalidOperationException error)
        {
            if (!_reported) Debug.LogWarning($"Wildfire: idle routing unavailable. {error.Message}");
            _reported = true;
        }
    }

    public override Decision Decide(BehaviorAgent agent)
    {
        if (!_safety.CanCheck) return Decision.ReleaseNow();
        var decision = _wander.Decide(agent);
        // The final root can release without finding a destination. Do not ask twice.
        if (decision.ShouldReleaseNow) return Decision.TransferNow(_wander, Decision.ReleaseNextTick());
        if (decision.Executor is WalkToPositionExecutor) _safety.CheckNewWalk();
        if (decision.Executor is WaitExecutor) _safety.BeginWait();
        return Decision.TransferNow(_wander, decision);
    }
}

// A native wander alternates a random position walk and a timed wait. Only
// these two actions are safe to shorten. A walk into a building, for example,
// can treat a cancelled destination as permission to enter it remotely.
public sealed class IdleFireSafety : TickableComponent, IAwakableComponent
{
    private readonly FireSafetyField _field;
    private BehaviorManager _manager = null!;
    private Walker _walker = null!;
    private Character _character = null!;
    private ControllableCharacter _control = null!;
    private Enterer _enterer = null!;
    private TimberbornOwnedWalker _motion = null!;
    private long _checked = -1;
    private bool _active;
    private bool _endingWait;
    // A bend is only a hint. Reloads and path changes must validate again.
    private Vector3? _onward;

    internal bool CanCheck => _active && _character.Alive && !_control.UnderControl && !_enterer.IsInside && _field.Ready;
    internal void Activate() => _active = true;

    public IdleFireSafety(FireSafetyField field) => _field = field;

    public void Awake()
    {
        _manager = GetComponent<BehaviorManager>();
        _walker = GetComponent<Walker>();
        _character = GetComponent<Character>();
        _control = GetComponent<ControllableCharacter>();
        _enterer = GetComponent<Enterer>();
        _motion = new TimberbornOwnedWalker(_walker, GetComponent<WalkerMover>());
        _walker.StartedNewPath += OnPathChanged;
    }

    private void OnPathChanged(object sender, StartedNewPathEventArgs args) => _checked = -1;

    public override void Tick()
    {
        if (!_manager.IsRunningBehavior<WanderRootBehavior>())
        {
            _endingWait = false;
            _onward = null;
            return;
        }
        if (!CanCheck) return;
        var here = Transform.position;
        if (_manager.IsRunningExecutor<WaitExecutor>())
        {
            // Resetting the timestamp every tick would keep the beaver waiting forever.
            if (!_endingWait && !_field.CanWait(here))
            {
                GetComponent<WaitExecutor>().LaunchForSpecifiedTime(0);
                _endingWait = true;
            }
            return;
        }

        _endingWait = false;
        if (!_manager.IsRunningExecutor<WalkToPositionExecutor>()) return;
        if (_walker.Stopped())
        {
            if (_onward is { } end)
            {
                _onward = null;
                if (!_field.SafePosition(here)) Launch(end, null);
            }
            return;
        }
        if (_checked == _field.Revision) return;
        _checked = _field.Revision;
        if (NativeWalkProgress.Instance.Read(_walker.PathFollower) is not { } route ||
            route.Next >= route.Path.Count || _field.CanWander(here, route.Path, route.Next, _onward)) return;

        RedirectOrStop();
    }

    // A failed walk can lead straight to a new wait between safety ticks.
    internal void BeginWait() => _endingWait = false;

    internal void CheckNewWalk()
    {
        _onward = null;
        _checked = _field.Revision;
        if (!_walker.Stopped() && !_field.CanWander(Transform.position, _walker.PathCorners, 0))
            RedirectOrStop();
    }

    private void RedirectOrStop()
    {
        var here = Transform.position;
        // Keep the original executor and its normal arrival/wait sequence.
        // An unsafe destination from safe ground needs no new path search.
        _onward = null;
        if (!_field.SafePosition(here) && _field.TryFindRefuge(here, out var first, out var onward))
            Launch(first, onward);
        else Stop();
    }

    private void Launch(Vector3 first, Vector3? onward)
    {
        if (GetComponent<WalkToPositionExecutor>().Launch(first) != ExecutorStatus.Running) return;
        if (_field.CanWander(Transform.position, _walker.PathCorners, 0, onward))
            _onward = onward;
        else Stop();
    }

    private void Stop()
    {
        _motion.Stop();
        _motion.ReleasePause();
    }
}
