namespace Wildfire.Timberborn.FireBell;

// A keeper can sound the alarm before any volunteer accepts the job.
// The last returning bucket must not keep it going once the fire is out.
internal sealed class BellAlarm
{
    private const float Period = 1.06f;
    private float _phase;
    private float _strength;

    internal static bool Calling(BellStandby state) =>
        state is BellStandby.NoParticipation or BellStandby.NoCrew or BellStandby.NoVolunteer or BellStandby.OutOfRange or
            BellStandby.NoApproach or BellStandby.NoStorage or BellStandby.NoShore or BellStandby.NoBackup or BellStandby.Rechecking;

    internal bool Moving => _strength > 0;
    internal float Yoke => 29 * _strength * MathF.Sin(_phase);
    internal float Striker => -38 * _strength * MathF.Sin(_phase + .65f);
    internal float Pull => -Yoke + 7 * _strength * MathF.Sin(_phase - 1);

    internal void Advance(bool calling, float deltaTime, float speed)
    {
        float step = deltaTime * Math.Clamp(speed, 0, 1.5f);
        _strength = Math.Clamp(_strength + (calling ? 3 : -1.4f) * step, 0, 1);
        _phase = Moving ? (_phase + step * (2 * MathF.PI / Period)) % (2 * MathF.PI) : 0;
    }
}
