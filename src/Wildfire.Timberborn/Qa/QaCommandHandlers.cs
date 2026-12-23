namespace Wildfire.Timberborn.Qa;

// The settlement supplies all eight actions together. Standalone bridges
// can expose individual commands without a Timberborn runtime.
internal interface IQaWorldChanges :
    ITimberbornQaDeltaStimulus,
    ITimberbornQaBuildingBurnoutStimulus,
    ITimberbornQaWaterSuppressionStimulus,
    ITimberbornQaAshWaterStimulus,
    ITimberbornQaBurnDurationStimulus,
    ITimberbornQaFireSimParameterPresetSelector,
    ITimberbornQaInventoryAdjuster,
    ITimberbornQaStoredMaterialStimulus
{
}

internal readonly struct QaCommandHandlers
{
    internal ITimberbornQaDeltaStimulus? Delta { get; init; }
    internal ITimberbornQaBuildingBurnoutStimulus? Burnout { get; init; }
    internal ITimberbornQaWaterSuppressionStimulus? Suppression { get; init; }
    internal ITimberbornQaBurnDurationStimulus? Duration { get; init; }
    internal ITimberbornQaFireSimParameterPresetSelector? Preset { get; init; }
    internal ITimberbornQaAshWaterStimulus? AshWater { get; init; }
    internal ITimberbornQaInventoryAdjuster? Inventory { get; init; }
    internal ITimberbornQaStoredMaterialStimulus? StoredMaterial { get; init; }
    internal ITimberbornQaSoilMoistureMapProbe? Soil { get; init; }
    internal ITimberbornQaAshCellProbe? Ash { get; init; }
    internal ITimberbornQaBorrowedDuty? Duty { get; init; }
    internal ITimberbornQaSession? Session { get; init; }

    internal QaCommandHandlers(IQaWorldChanges world) : this()
    {
        Delta = world;
        Burnout = world;
        Suppression = world;
        Duration = world;
        Preset = world;
        AshWater = world;
        Inventory = world;
        StoredMaterial = world;
    }
}
