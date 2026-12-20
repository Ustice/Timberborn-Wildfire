using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Fan;

public sealed class FanRotor : BaseComponent, IPostInitializableEntity, ILateUpdatableComponent
{
    private readonly SpeedManager _speed;
    private SmokeFan _fan = null!;
    private Transform? _rotor;

    public FanRotor(SpeedManager speed) => _speed = speed;
    public void PostInitializeEntity()
    {
        _fan = GetComponent<SmokeFan>();
        _rotor = Transform.Find("#Finished/Rotor");
    }

    public void LateUpdate()
    {
        if (!_rotor || _speed.CurrentSpeed == 0 || _fan.Power == 0) return;
        float rate = 340f * _fan.Power / FanDraft.FullPower;
        _rotor!.Rotate(Vector3.forward, rate * Time.deltaTime * Mathf.Min(2, _speed.CurrentSpeed));
    }
}
