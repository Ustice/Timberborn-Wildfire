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
        var crop = FindOrRegister(fire.RequireInitializedGrid(), damage, selection, log);
        // RegisterTargets publishes a new dictionary. Read it only after selection.
        return controller.QueueQaDeltaStimulus(selector, damage?.States, selectedCropTarget: crop);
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
