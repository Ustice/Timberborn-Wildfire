using System.IO;

namespace Wildfire.Research;

public sealed partial class GroveProbe
{
#if RUNNER_DRILL
    private RunnerOffer runner;
#endif
    private GroveRecovery recovery;
    private bool recovered;
    private GroveClearing clearing;

    private void PrepareJobs()
    {
        if (trial.Traffic) traffic=new GroveTraffic(path,population,entities,site);
        if (trial.ClearTiles is { Length: >0 }) clearing=new GroveClearing(cutting,entities,site,trial.ClearTiles,trial.PreparationTicks);
#if RUNNER_DRILL
        if (!trial.Forest || !trial.Traffic || trial.Ignition!=110 || trial.Irrigation ||
            !File.Exists(Path.Combine(path,"runner"))) throw new InvalidDataException("Wrong runner fixture");
        // The copy starts close to the end of a shift. Leave employment,
        // working hours and personal needs alone and wait until morning.
        waiting=RunnerOffer.Preparation;
        runner=RunnerOffer.Prepare(entities,site,service,cutting);
#endif
    }

    private void EndClearing()
    {
        clearing?.Dispose();
        clearing=null;
    }
}
