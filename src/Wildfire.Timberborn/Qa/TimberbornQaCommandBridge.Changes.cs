namespace Wildfire.Timberborn.Qa;

public sealed partial class TimberbornQaCommandBridge
{
    private void RegisterSimulatorChanges(QaCommandHandlers handlers)
    {
        if (handlers.Delta is { } delta && delta != NullTimberbornQaDeltaStimulus.Instance)
            RegisterChange(QaDeltaStimulusCommand, TimberbornQaFieldTargetSelectors.IsKnown,
                (name, target) => Success(name,
                    delta.QueueDeltaStimulus(target ?? TimberbornQaFieldTargetSelectors.Default), QaStimulusText.Reply));

        if (handlers.Burnout is { } burnout && burnout != NullTimberbornQaBuildingBurnoutStimulus.Instance)
            RegisterChange(QaBuildingBurnoutStimulusCommand, null,
                (name, _) => Success(name, burnout.QueueBuildingBurnoutStimulus(), QaStimulusText.Reply));

        if (handlers.Suppression is { } suppression && suppression != NullTimberbornQaWaterSuppressionStimulus.Instance)
            RegisterChange(QaWaterSuppressionStimulusCommand, QaImportedTargets.SupportsWaterSuppression,
                (name, target) => Success(name,
                    suppression.QueueWaterSuppressionStimulus(target ?? TimberbornQaFieldTargetSelectors.Default),
                    QaStimulusText.Reply));

        if (handlers.AshWater is { } ashWater && ashWater != NullTimberbornQaAshWaterStimulus.Instance)
            RegisterChange(QaAshWaterStimulusCommand, TimberbornQaAshWaterStimulusTargets.IsKnownTarget,
                (name, target) => target is null
                    ? Usage(name, "target: clean or tainted")
                    : Success(name, ashWater.QueueAshWaterStimulus(target), QaStimulusText.Reply));

        if (handlers.Duration is { } duration && duration != NullTimberbornQaBurnDurationStimulus.Instance)
            RegisterChange(QaBurnDurationStimulusCommand, TimberbornQaBurnDurationStimulusTargets.IsKnownTarget,
                (name, target) => target is null
                    ? Usage(name, "target: low, medium, or high")
                    : Success(name, duration.QueueBurnDurationStimulus(target), QaStimulusText.Reply));

        if (handlers.Preset is { } preset && preset != NullTimberbornQaFireSimParameterPresetSelector.Instance)
            RegisterChange(QaFirePresetCommand, arg => TimberbornFireSimParameterPresets.TryGet(arg, out _),
                (name, arg) => arg is null
                    ? Usage(name, $"preset: {string.Join(", ", TimberbornFireSimParameterPresets.All.Select(p => p.Name))}")
                    : Success(name, preset.SelectFireSimParameterPreset(arg), QaStimulusText.Reply));

        // These two commands accept any single word through preflight so an
        // unknown name gets the same usage reply as an omitted argument.
        if (handlers.Inventory is { } inventory && inventory != NullTimberbornQaInventoryAdjuster.Instance)
            RegisterChange(QaAdjustInventoryCommand, _ => true,
                (name, profile) => profile is null || !TimberbornQaInventoryAdjustmentProfiles.IsKnown(profile)
                    ? Usage(name, $"profile: {string.Join(", ", TimberbornQaInventoryAdjustmentProfiles.All)}")
                    : Success(name, inventory.AdjustInventory(profile), QaStimulusText.Reply));

        if (handlers.StoredMaterial is { } stored && stored != NullTimberbornQaStoredMaterialStimulus.Instance)
            RegisterChange(QaStoredMaterialStimulusCommand, _ => true,
                (name, target) => target is null || !TimberbornQaStoredMaterialStimulusTargets.IsKnown(target)
                    ? Usage(name, $"target: {string.Join(", ", TimberbornQaStoredMaterialStimulusTargets.All)}")
                    : Success(name, stored.QueueStoredMaterialStimulus(target), QaStimulusText.Reply));
    }

    private void RegisterChange(string name, Func<string, bool>? acceptsArgument,
        Func<string, string?, TimberbornQaCommandResult> run) =>
        AddRoute(name, new Route(request => run(name, request.Argument),
            Advertised: true, ChangesSimulator: true, acceptsArgument));

    // Capture the settlement after the action, then format its typed result.
    private TimberbornQaCommandResult Success<T>(string name, T result, Func<T, string> reply) =>
        TimberbornQaCommandResult.CreateSuccess(name, _stateProvider.GetState(), KnownCommands, reply(result));

    private TimberbornQaCommandResult Usage(string name, string expected) =>
        TimberbornQaCommandResult.CreateFailure(name, $"Command '{name}' requires one {expected}.",
            _stateProvider.GetState(), KnownCommands);
}
