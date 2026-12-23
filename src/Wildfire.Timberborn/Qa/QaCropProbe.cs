using Wildfire.Core;

namespace Wildfire.Timberborn.Qa;

internal interface IQaCropSelection
{
    TimberbornQaSelectedCropTarget? FindSelectedTarget(FireGrid grid,
        IReadOnlyDictionary<TimberbornBurnDamageTargetKey, TimberbornBurnDamageTargetState> states);

    TimberbornLiveCropBurnDamageTargets CollectSelectedTargets(FireGrid grid);
}

internal static class QaCropProbe
{
    internal static TimberbornQaDeltaStimulusResult Queue(TimberbornFireSystem fire, string selector,
        TimberbornBurnDamageService? damage, IQaCropSelection selection, ITimberbornFireLogSink log)
    {
        var controller = fire.Qa;
        return controller.QueueQaDeltaStimulus(selector, damage?.States,
            selectedCropTarget: FindOrRegister(fire.RequireInitializedGrid(), damage, selection, log));
    }

    private static TimberbornQaSelectedCropTarget? FindOrRegister(FireGrid grid,
        TimberbornBurnDamageService? damage, IQaCropSelection selection, ITimberbornFireLogSink log)
    {
        if (damage is null) return null;

        try
        {
            return selection.FindSelectedTarget(grid, damage.States);
        }
        catch (InvalidOperationException) when (damage.States.Count == 0)
        {
            // Registration replaces the whole ledger. Never overwrite existing owners.
            var targets = selection.CollectSelectedTargets(grid);
            if (targets.Registrations.Count == 0) throw;
            var summary = damage.RegisterTargets(grid, targets.Registrations, targets.Descriptors);
            log.Info(QaStimulusText.CropRegistered(summary));
            return selection.FindSelectedTarget(grid, damage.States);
        }
    }
}
