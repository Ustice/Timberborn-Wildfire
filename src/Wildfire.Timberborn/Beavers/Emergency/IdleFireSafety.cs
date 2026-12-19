using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.CharacterControlSystem;
using Timberborn.Characters;
using Timberborn.EnterableSystem;
using Timberborn.TickSystem;
using Timberborn.WalkingSystem;
using Timberborn.Wandering;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Beavers.Emergency;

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
    private bool _endingWait;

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
            return;
        }
        if (!_character.Alive || _control.UnderControl || _enterer.IsInside || !_field.Ready) return;
        var here = Transform.position;
        if (_manager.IsRunningExecutor<WaitExecutor>())
        {
            // Resetting the timestamp every tick would keep the beaver waiting forever.
            if (!_endingWait && !_field.SafePosition(here))
            {
                GetComponent<WaitExecutor>().LaunchForSpecifiedTime(0);
                _endingWait = true;
            }
            return;
        }

        _endingWait = false;
        if (!_manager.IsRunningExecutor<WalkToPositionExecutor>() || _walker.Stopped() ||
            _checked == _field.Revision) return;
        _checked = _field.Revision;
        if (NativeWalkProgress.Instance.Read(_walker.PathFollower) is not { } route ||
            route.Next >= route.Path.Count || _field.CanWander(here, route.Path, route.Next)) return;

        // Keep the original executor and its normal arrival/wait sequence.
        // An unsafe destination from safe ground needs no new path search.
        if (!_field.SafePosition(here) && _field.TryFindRefuge(here, out var end))
        {
            var result = GetComponent<WalkToPositionExecutor>().Launch(end);
            if (result != ExecutorStatus.Running || _field.CanWander(here, _walker.PathCorners, 0)) return;
        }
        _motion.Stop();
        _motion.ReleasePause();
    }
}
