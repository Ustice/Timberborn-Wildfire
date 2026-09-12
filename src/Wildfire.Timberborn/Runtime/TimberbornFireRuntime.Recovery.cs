using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    internal bool CanRebuildOwnedStructure => _ownedSession is not null && !_resources.IsIndeterminate && IsWildfireEnabled();

    internal string RebuildOwnedStructure(Guid owner, ITimberbornOwnedStructureRebuildApi api)
    {
        try
        {
            if (!CanRebuildOwnedStructure || _ownedDependencies?.SettleLoadedWorld() != true)
                return "Wildfire.Recovery.Unavailable";
            var replacement = _ownedSession!.RebuildDamagedStructure(owner, api);
            _logSink.Info($"wildfire_owned_player_rebuild original={owner} replacement={replacement} full_cost=True");
            return "Wildfire.Recovery.Started";
        }
        catch (Exception failure)
        {
            // The resource guard distinguishes a safe preparation refusal from an uncertain mutation.
            // The latter already prohibits continuation and saving; never retry or refund it here.
            _logSink.Warning($"wildfire_owned_player_rebuild_rejected original={owner} indeterminate={_resources.IsIndeterminate} {failure}");
            return _resources.IsIndeterminate ? "Wildfire.Recovery.Failed" :
                failure is TimberbornStructureRebuildRefusal refusal ? refusal.LocalizationKey : "Wildfire.Recovery.Refused";
        }
    }
}
