using Timberborn.Localization;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    internal event Action<TimberbornFireSystem>? PreparingFireTick;
    internal event Action<GpuFireStepResult>? CompletedFireTick;

    internal void PublishNaturalIgnition(int cell, NaturalIgnitionKind kind) =>
        _playerFireAlerts.SendLocationWarning(cell, kind == NaturalIgnitionKind.DeadVegetation
            ? _loc.T("Wildfire.Spark.DeadAlert")
            : _loc.T("Wildfire.Spark.WorkshopAlert"));
}
