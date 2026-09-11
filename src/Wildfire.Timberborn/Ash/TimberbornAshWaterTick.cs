using Timberborn.TickSystem;

namespace Wildfire.Timberborn.Ash;

/// <summary>Native liquid observations belong after parallel ticking, not GPU frame followups.</summary>
public sealed class TimberbornAshWaterTick : ITickableSingleton, ILateTickable
{
    private readonly TimberbornFireRuntime _runtime;
    public TimberbornAshWaterTick(TimberbornFireRuntime runtime) => _runtime = runtime;
    public void Tick() => _runtime.ApplySettledAshWaterEffects();
}
