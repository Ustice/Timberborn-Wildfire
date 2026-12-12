using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.TimeSystem;
using UnityEngine;

namespace Wildfire.Timberborn.FireBell;

public sealed class BellPresentation : BaseComponent, IPostInitializableEntity, ILateUpdatableComponent
{
    private readonly SpeedManager _speed;
    private readonly BellAlarm _alarm = new();
    private FireBellStation? _station;
    private Rig? _rig;

    public BellPresentation(SpeedManager speed) => _speed = speed;

    public void PostInitializeEntity() => _station = GetComponent<FireBellStation>();

    public void LateUpdate()
    {
        if (_station is null) return;
        try
        {
            bool calling = _station.Finished && BellAlarm.Calling(_station.Standby);
            if (!calling && !_alarm.Moving) return;
            _rig ??= new Rig(Transform);
            _alarm.Advance(calling, Time.deltaTime, _speed.CurrentSpeed);
            _rig.Pose(_alarm);
        }
        catch (Exception error)
        {
            _station = null;
            Debug.LogWarning($"wildfire_bell_motion status=unavailable error={error}");
        }
    }

    // Resolve all three moving parts before writing any pose. The collider
    // and static frame live outside this hierarchy.
    private sealed class Rig
    {
        private readonly Transform _yoke, _striker, _pull;

        internal Rig(Transform building)
        {
            _yoke = building.Find("#Finished/Scene Collection/#AlarmYoke");
            _striker = _yoke.Find("#AlarmStriker");
            _pull = _yoke.Find("#AlarmPull");
            if (!_striker || !_pull) throw new InvalidOperationException("Incomplete Fire Bell mechanism.");
        }

        internal void Pose(BellAlarm alarm)
        {
            _yoke.localRotation = Quaternion.AngleAxis(alarm.Yoke, Vector3.right);
            _striker.localRotation = Quaternion.AngleAxis(alarm.Striker, Vector3.right);
            _pull.localRotation = Quaternion.AngleAxis(alarm.Pull, Vector3.right);
        }
    }
}
