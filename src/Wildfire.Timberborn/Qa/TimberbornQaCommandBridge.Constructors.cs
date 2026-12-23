namespace Wildfire.Timberborn.Qa;

// Preserve the public constructors used by standalone clients.
public sealed partial class TimberbornQaCommandBridge
{
    public TimberbornQaCommandBridge()
        : this(TimberbornQaCommandStateProvider.Placeholder, NullTimberbornQaCommandLogSink.Instance) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, logSink, access, default) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, NullTimberbornQaBuildingBurnoutStimulus.Instance, logSink,
            access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, buildingBurnoutStimulus,
            NullTimberbornQaWaterSuppressionStimulus.Instance, logSink, access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, buildingBurnoutStimulus, waterSuppressionStimulus,
            NullTimberbornQaBurnDurationStimulus.Instance, logSink, access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaBurnDurationStimulus burnDurationStimulus,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, buildingBurnoutStimulus, waterSuppressionStimulus,
            burnDurationStimulus, NullTimberbornQaFireSimParameterPresetSelector.Instance, logSink,
            access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaBurnDurationStimulus burnDurationStimulus,
        ITimberbornQaFireSimParameterPresetSelector fireSimParameterPresetSelector,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, deltaStimulus, buildingBurnoutStimulus, waterSuppressionStimulus,
            burnDurationStimulus, fireSimParameterPresetSelector,
            NullTimberbornQaSoilMoistureMapProbe.Instance, logSink, access: access) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaSoilMoistureMapProbe soilMoistureMapProbe,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider ?? throw new ArgumentNullException(nameof(stateProvider)), logSink, access,
            new QaCommandHandlers { Soil = soilMoistureMapProbe ?? throw new ArgumentNullException(nameof(soilMoistureMapProbe)) }) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaAshCellProbe ashCellProbe,
        ITimberbornQaCommandLogSink logSink,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics)
        : this(stateProvider, logSink, access, new QaCommandHandlers { Ash = ashCellProbe }) { }

    public TimberbornQaCommandBridge(
        ITimberbornQaCommandStateProvider stateProvider,
        ITimberbornQaDeltaStimulus deltaStimulus,
        ITimberbornQaBuildingBurnoutStimulus buildingBurnoutStimulus,
        ITimberbornQaWaterSuppressionStimulus waterSuppressionStimulus,
        ITimberbornQaBurnDurationStimulus burnDurationStimulus,
        ITimberbornQaFireSimParameterPresetSelector fireSimParameterPresetSelector,
        ITimberbornQaSoilMoistureMapProbe soilMoistureMapProbe,
        ITimberbornQaCommandLogSink logSink,
        ITimberbornQaAshCellProbe? ashCellProbe = null,
        ITimberbornQaAshWaterStimulus? ashWaterStimulus = null,
        ITimberbornQaInventoryAdjuster? inventoryAdjuster = null,
        ITimberbornQaStoredMaterialStimulus? storedMaterialStimulus = null,
        TimberbornQaCommandAccess access = TimberbornQaCommandAccess.Diagnostics,
        ITimberbornQaBorrowedDuty? borrowedDuty = null,
        ITimberbornQaSession? session = null)
        : this(stateProvider ?? throw new ArgumentNullException(nameof(stateProvider)), logSink, access, new QaCommandHandlers
        {
            Delta = deltaStimulus ?? throw new ArgumentNullException(nameof(deltaStimulus)),
            Burnout = buildingBurnoutStimulus ?? throw new ArgumentNullException(nameof(buildingBurnoutStimulus)),
            Suppression = waterSuppressionStimulus ?? throw new ArgumentNullException(nameof(waterSuppressionStimulus)),
            Duration = burnDurationStimulus ?? throw new ArgumentNullException(nameof(burnDurationStimulus)),
            Preset = fireSimParameterPresetSelector ?? throw new ArgumentNullException(nameof(fireSimParameterPresetSelector)),
            Soil = soilMoistureMapProbe ?? throw new ArgumentNullException(nameof(soilMoistureMapProbe)),
            AshWater = ashWaterStimulus,
            Inventory = inventoryAdjuster,
            StoredMaterial = storedMaterialStimulus,
            Ash = ashCellProbe,
            Duty = borrowedDuty,
            Session = session,
        }) { }
}
