using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    internal event Action<TimberbornFireSystem>? PreparingFireTick;
    internal event Action<GpuFireStepResult>? CompletedFireTick;

    internal void PublishNaturalIgnition(int cell, NaturalIgnitionKind kind) =>
        _playerFireAlerts.PublishIgnitionCause(cell, kind == NaturalIgnitionKind.DeadVegetation
            ? "Wildfire: dry dead vegetation caught fire. Clear dead growth or keep it irrigated."
            : "Wildfire: a fuel-burning workshop started a fire. Keep the area wet and response water ready.");
}
