using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

// Heat and contamination from the same stock loss must target the same world.
internal sealed class StoredGoodPulses
{
    private readonly TimberbornQueuedFireSimHeatPulseSink _heat;
    private readonly TimberbornQueuedStoredGoodContaminationPulseSink _contamination;

    internal StoredGoodPulses(FireGrid grid, ITimberbornNativeBlastRadiusApi blasts, WildfireReleaseSettings settings)
    {
        _heat = new(grid);
        _contamination = new(grid);
        Consequences = new(grid, () => TimberbornExplosiveInfrastructureConsequenceSettings.FromSnapshot(settings.GetSnapshot()),
            blasts, _heat, _contamination);
    }

    internal TimberbornStoredGoodHazardConsequenceSink Consequences { get; }

    internal void Attach(TimberbornFireSystem system)
    {
        _heat.Attach(system);
        _contamination.Attach(system);
    }

    internal void Detach()
    {
        _heat.Detach();
        _contamination.Detach();
    }
}
