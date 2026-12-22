using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public readonly record struct TimberbornFireCellDeltaDecision(
    int CellIndex,
    ushort OldCell,
    ushort NewCell,
    int OldFuel,
    int NewFuel,
    int OldHeat,
    int NewHeat,
    int OldWater,
    int NewWater,
    bool WasBurning,
    bool IsBurning,
    bool FuelDepleted,
    uint TargetId = 0,
    uint SlotId = 0)
{
    public bool StartedBurning => !WasBurning && IsBurning;

    public bool StoppedBurning => WasBurning && !IsBurning;

    public bool HeatChanged => OldHeat != NewHeat;

    public bool FuelChanged => OldFuel != NewFuel;

    public bool WaterChanged => OldWater != NewWater;

    public bool ShouldUpdateDebugVisualState =>
        StartedBurning ||
        StoppedBurning ||
        HeatChanged ||
        FuelChanged ||
        WaterChanged;

    public bool ShouldTriggerVisualEffect => ShouldUpdateDebugVisualState;

    public bool ShouldApplyGameplayConsequence =>
        StartedBurning ||
        StoppedBurning ||
        FuelDepleted;

    public bool ShouldEmitAlert =>
        StartedBurning ||
        FuelDepleted;

    public static TimberbornFireCellDeltaDecision FromDelta(CellDelta delta)
    {
        int oldFuel = PackedCell.Fuel(delta.OldCell);
        int newFuel = PackedCell.Fuel(delta.NewCell);

        return new TimberbornFireCellDeltaDecision(
            delta.CellIndex,
            delta.OldCell,
            delta.NewCell,
            oldFuel,
            newFuel,
            PackedCell.Heat(delta.OldCell),
            PackedCell.Heat(delta.NewCell),
            PackedCell.Water(delta.OldCell),
            PackedCell.Water(delta.NewCell),
            PackedCell.BurningLevel(delta.OldCell) > 0,
            PackedCell.BurningLevel(delta.NewCell) > 0,
            FuelDepleted: oldFuel > 0 && newFuel == 0,
            TargetId: delta.TargetId,
            SlotId: delta.SlotId);
    }
}

public readonly record struct TimberbornFireDebugVisualCellState(
    int CellIndex,
    uint Tick,
    ushort PackedCellValue)
{
    public int Fuel => PackedCell.Fuel(PackedCellValue);

    public int Heat => PackedCell.Heat(PackedCellValue);

    public int Water => PackedCell.Water(PackedCellValue);

    public bool IsBurning => PackedCell.BurningLevel(PackedCellValue) > 0;

    public bool IsSpentFuel => Fuel == 0;

    public static TimberbornFireDebugVisualCellState FromDecision(uint tick, TimberbornFireCellDeltaDecision decision)
    {
        return new TimberbornFireDebugVisualCellState(
            decision.CellIndex,
            tick,
            decision.NewCell);
    }
}

public enum TimberbornFireVisualEffectKind
{
    HeatChanged,
    BurningStarted,
    BurningStopped,
    FuelSpent,
    FuelChanged,
    WaterChanged,
}

public readonly record struct TimberbornFireVisualEffectEvent(
    int CellIndex,
    uint Tick,
    TimberbornFireVisualEffectKind Kind,
    int Fuel,
    int Heat,
    int OldWater,
    int Water,
    bool IsBurning)
{
    public static TimberbornFireVisualEffectEvent FromDecision(uint tick, TimberbornFireCellDeltaDecision decision)
    {
        return new TimberbornFireVisualEffectEvent(
            decision.CellIndex,
            tick,
            SelectKind(decision),
            decision.NewFuel,
            decision.NewHeat,
            decision.OldWater,
            decision.NewWater,
            decision.IsBurning);
    }

    private static TimberbornFireVisualEffectKind SelectKind(TimberbornFireCellDeltaDecision decision)
    {
        if (decision.FuelDepleted)
        {
            return TimberbornFireVisualEffectKind.FuelSpent;
        }

        if (decision.StartedBurning)
        {
            return TimberbornFireVisualEffectKind.BurningStarted;
        }

        if (decision.StoppedBurning)
        {
            return TimberbornFireVisualEffectKind.BurningStopped;
        }

        if (decision.FuelChanged)
        {
            return TimberbornFireVisualEffectKind.FuelChanged;
        }

        return decision.WaterChanged
            ? TimberbornFireVisualEffectKind.WaterChanged
            : TimberbornFireVisualEffectKind.HeatChanged;
    }
}

public enum TimberbornFireGameplayConsequenceKind
{
    FireStarted,
    FireStopped,
    FuelSpent,
}

public readonly record struct TimberbornFireGameplayConsequence(
    int CellIndex,
    uint Tick,
    TimberbornFireGameplayConsequenceKind Kind,
    int Fuel,
    int Heat,
    int Water)
{
    public static TimberbornFireGameplayConsequence FromDecision(uint tick, TimberbornFireCellDeltaDecision decision)
    {
        return new TimberbornFireGameplayConsequence(
            decision.CellIndex,
            tick,
            SelectKind(decision),
            decision.NewFuel,
            decision.NewHeat,
            decision.NewWater);
    }

    private static TimberbornFireGameplayConsequenceKind SelectKind(TimberbornFireCellDeltaDecision decision)
    {
        if (decision.FuelDepleted)
        {
            return TimberbornFireGameplayConsequenceKind.FuelSpent;
        }

        return decision.StartedBurning
            ? TimberbornFireGameplayConsequenceKind.FireStarted
            : TimberbornFireGameplayConsequenceKind.FireStopped;
    }
}

public readonly record struct TimberbornBuildingBurnoutConsequence(
    int CellIndex,
    uint Tick,
    bool ShouldApplyBurnout,
    int Fuel,
    int Heat,
    int Water)
{
    public static TimberbornBuildingBurnoutConsequence FromDecision(
        uint tick,
        TimberbornFireCellDeltaDecision decision)
    {
        return new TimberbornBuildingBurnoutConsequence(
            decision.CellIndex,
            tick,
            decision.FuelDepleted,
            decision.NewFuel,
            decision.NewHeat,
            decision.NewWater);
    }
}

public readonly record struct TimberbornBuildingBurnoutConsequenceResult(
    bool MatchedBuildingCell,
    bool AppliedConsequence);

public readonly record struct TimberbornBuildingBurnoutConsequenceSummary(
    int ConsideredDeltaCount,
    int MatchedBuildingCellCount,
    int AppliedConsequenceCount)
{
    public static readonly TimberbornBuildingBurnoutConsequenceSummary Empty = new(
        ConsideredDeltaCount: 0,
        MatchedBuildingCellCount: 0,
        AppliedConsequenceCount: 0);
}

public enum TimberbornFireAlertKind
{
    FireStarted,
    FuelSpent,
}

public readonly record struct TimberbornFireAlertEvent(
    int CellIndex,
    uint Tick,
    TimberbornFireAlertKind Kind,
    int Heat)
{
    public static TimberbornFireAlertEvent FromDecision(uint tick, TimberbornFireCellDeltaDecision decision)
    {
        return new TimberbornFireAlertEvent(
            decision.CellIndex,
            tick,
            decision.FuelDepleted ? TimberbornFireAlertKind.FuelSpent : TimberbornFireAlertKind.FireStarted,
            decision.NewHeat);
    }
}

public sealed class TimberbornFireDeltaConsumerSinks
{
    public static readonly TimberbornFireDeltaConsumerSinks Null = new();

    public TimberbornFireDeltaConsumerSinks(
        ITimberbornFireDebugVisualSink? debugVisualSink = null,
        ITimberbornFireVisualEffectSink? visualEffectSink = null,
        ITimberbornFireGameplayConsequenceSink? gameplayConsequenceSink = null,
        ITimberbornBuildingBurnoutConsequenceSink? buildingBurnoutConsequenceSink = null,
        ITimberbornStructureBurnDamageRollbackSink? structureBurnDamageRollbackSink = null,
        ITimberbornBurnDamageSink? burnDamageSink = null,
        ITimberbornCropBurnConsequenceSink? cropBurnConsequenceSink = null,
        ITimberbornTreeBurnConsequenceSink? treeBurnConsequenceSink = null,
        ITimberbornStoredGoodBurnConsequenceSink? storedGoodBurnConsequenceSink = null,
        ITimberbornExplosiveInfrastructureConsequenceSink? explosiveInfrastructureConsequenceSink = null,
        ITimberbornDetonatorFireSafetySink? detonatorFireSafetySink = null,
        ITimberbornTunnelFireSink? tunnelFireSink = null,
        ITimberbornPathInfrastructureFireSink? pathInfrastructureFireSink = null,
        ITimberbornPowerInfrastructureFireSink? powerInfrastructureFireSink = null,
        ITimberbornWaterInfrastructureFireSink? waterInfrastructureFireSink = null,
        ITimberbornAshFieldSink? ashFieldSink = null,
        ITimberbornFireAlertSink? alertSink = null)
    {
        DebugVisualSink = debugVisualSink ?? NullTimberbornFireDebugVisualSink.Instance;
        VisualEffectSink = visualEffectSink ?? NullTimberbornFireVisualEffectSink.Instance;
        GameplayConsequenceSink = gameplayConsequenceSink ?? NullTimberbornFireGameplayConsequenceSink.Instance;
        BuildingBurnoutConsequenceSink =
            buildingBurnoutConsequenceSink ?? NullTimberbornBuildingBurnoutConsequenceSink.Instance;
        StructureBurnDamageRollbackSink =
            structureBurnDamageRollbackSink ?? NullTimberbornStructureBurnDamageRollbackSink.Instance;
        BurnDamageSink = burnDamageSink ?? NullTimberbornBurnDamageSink.Instance;
        CropBurnConsequenceSink = cropBurnConsequenceSink ?? NullTimberbornCropBurnConsequenceSink.Instance;
        TreeBurnConsequenceSink = treeBurnConsequenceSink ?? NullTimberbornTreeBurnConsequenceSink.Instance;
        StoredGoodBurnConsequenceSink =
            storedGoodBurnConsequenceSink ?? NullTimberbornStoredGoodBurnConsequenceSink.Instance;
        ExplosiveInfrastructureConsequenceSink =
            explosiveInfrastructureConsequenceSink ?? NullTimberbornExplosiveInfrastructureConsequenceSink.Instance;
        DetonatorFireSafetySink =
            detonatorFireSafetySink ?? NullTimberbornDetonatorFireSafetySink.Instance;
        TunnelFireSink = tunnelFireSink ?? NullTimberbornTunnelFireSink.Instance;
        PathInfrastructureFireSink =
            pathInfrastructureFireSink ?? NullTimberbornPathInfrastructureFireSink.Instance;
        PowerInfrastructureFireSink =
            powerInfrastructureFireSink ?? NullTimberbornPowerInfrastructureFireSink.Instance;
        WaterInfrastructureFireSink =
            waterInfrastructureFireSink ?? NullTimberbornWaterInfrastructureFireSink.Instance;
        AshFieldSink = ashFieldSink ?? NullTimberbornAshFieldSink.Instance;
        AlertSink = alertSink ?? NullTimberbornFireAlertSink.Instance;
    }

    public ITimberbornFireDebugVisualSink DebugVisualSink { get; }

    public ITimberbornFireVisualEffectSink VisualEffectSink { get; }

    public ITimberbornFireGameplayConsequenceSink GameplayConsequenceSink { get; }

    public ITimberbornBuildingBurnoutConsequenceSink BuildingBurnoutConsequenceSink { get; }

    public ITimberbornStructureBurnDamageRollbackSink StructureBurnDamageRollbackSink { get; }

    public ITimberbornBurnDamageSink BurnDamageSink { get; }

    public ITimberbornCropBurnConsequenceSink CropBurnConsequenceSink { get; }

    public ITimberbornTreeBurnConsequenceSink TreeBurnConsequenceSink { get; }

    public ITimberbornStoredGoodBurnConsequenceSink StoredGoodBurnConsequenceSink { get; }

    public ITimberbornExplosiveInfrastructureConsequenceSink ExplosiveInfrastructureConsequenceSink { get; }

    public ITimberbornDetonatorFireSafetySink DetonatorFireSafetySink { get; }

    public ITimberbornTunnelFireSink TunnelFireSink { get; }

    public ITimberbornPathInfrastructureFireSink PathInfrastructureFireSink { get; }

    public ITimberbornPowerInfrastructureFireSink PowerInfrastructureFireSink { get; }

    public ITimberbornWaterInfrastructureFireSink WaterInfrastructureFireSink { get; }

    public ITimberbornAshFieldSink AshFieldSink { get; }

    public ITimberbornFireAlertSink AlertSink { get; }
}

public sealed class TimberbornFireDebugVisualStateSink : ITimberbornFireDebugVisualSink
{
    private readonly Dictionary<int, TimberbornFireDebugVisualCellState> _states = new();

    public IReadOnlyDictionary<int, TimberbornFireDebugVisualCellState> States => _states;

    public void Clear()
    {
        _states.Clear();
    }

    public void UpdateDebugVisualState(TimberbornFireDebugVisualCellState state)
    {
        _states[state.CellIndex] = state;
    }
}

public interface ITimberbornFireDebugVisualSink
{
    void UpdateDebugVisualState(TimberbornFireDebugVisualCellState state);
}

public interface ITimberbornFireVisualEffectSink
{
    void UpdateVisualEffect(TimberbornFireVisualEffectEvent effectEvent);
}

public interface ITimberbornFireVisualEffectDispatchSink : ITimberbornFireVisualEffectSink
{
    void BeginVisualEffectDispatch(uint tick);

    void CompleteVisualEffectDispatch(uint tick);
}

public interface ITimberbornFireGameplayConsequenceSink
{
    void ApplyConsequence(TimberbornFireGameplayConsequence consequence);
}

public interface ITimberbornBuildingBurnoutConsequenceSink
{
    TimberbornBuildingBurnoutConsequenceSummary ApplyConsequences(
        uint tick,
        IReadOnlyList<TimberbornFireCellDeltaDecision> decisions);
}

public interface ITimberbornBuildingBurnoutConsequenceApi
{
    TimberbornBuildingBurnoutConsequenceResult ApplyConsequence(TimberbornBuildingBurnoutConsequence consequence);
}

public interface ITimberbornFireAlertSink
{
    void PublishAlert(TimberbornFireAlertEvent alertEvent);
}

public interface ITimberbornFireAlertDispatchSink : ITimberbornFireAlertSink
{
    void BeginAlertDispatch(uint tick);

    void CompleteAlertDispatch(uint tick);
}

public sealed class TimberbornBuildingBurnoutConsequenceSink : ITimberbornBuildingBurnoutConsequenceSink
{
    private readonly ITimberbornBuildingBurnoutConsequenceApi _consequenceApi;

    public TimberbornBuildingBurnoutConsequenceSink(ITimberbornBuildingBurnoutConsequenceApi consequenceApi)
    {
        _consequenceApi = consequenceApi ?? throw new ArgumentNullException(nameof(consequenceApi));
    }

    public TimberbornBuildingBurnoutConsequenceSummary ApplyConsequences(
        uint tick,
        IReadOnlyList<TimberbornFireCellDeltaDecision> decisions)
    {
        TimberbornBuildingBurnoutConsequenceResult[] results = decisions
            .Select(decision => TimberbornBuildingBurnoutConsequence.FromDecision(tick, decision))
            .Select(_consequenceApi.ApplyConsequence)
            .ToArray();

        return new TimberbornBuildingBurnoutConsequenceSummary(
            ConsideredDeltaCount: decisions.Count,
            MatchedBuildingCellCount: results.Count(static result => result.MatchedBuildingCell),
            AppliedConsequenceCount: results.Count(static result => result.AppliedConsequence));
    }
}

public sealed class NullTimberbornFireDebugVisualSink : ITimberbornFireDebugVisualSink
{
    public static readonly NullTimberbornFireDebugVisualSink Instance = new();

    private NullTimberbornFireDebugVisualSink()
    {
    }

    public void UpdateDebugVisualState(TimberbornFireDebugVisualCellState state)
    {
    }
}

public sealed class NullTimberbornFireVisualEffectSink : ITimberbornFireVisualEffectSink
{
    public static readonly NullTimberbornFireVisualEffectSink Instance = new();

    private NullTimberbornFireVisualEffectSink()
    {
    }

    public void UpdateVisualEffect(TimberbornFireVisualEffectEvent effectEvent)
    {
    }
}

public sealed class NullTimberbornFireGameplayConsequenceSink : ITimberbornFireGameplayConsequenceSink
{
    public static readonly NullTimberbornFireGameplayConsequenceSink Instance = new();

    private NullTimberbornFireGameplayConsequenceSink()
    {
    }

    public void ApplyConsequence(TimberbornFireGameplayConsequence consequence)
    {
    }
}

public sealed class NullTimberbornBuildingBurnoutConsequenceSink : ITimberbornBuildingBurnoutConsequenceSink
{
    public static readonly NullTimberbornBuildingBurnoutConsequenceSink Instance = new();

    private NullTimberbornBuildingBurnoutConsequenceSink()
    {
    }

    public TimberbornBuildingBurnoutConsequenceSummary ApplyConsequences(
        uint tick,
        IReadOnlyList<TimberbornFireCellDeltaDecision> decisions)
    {
        return TimberbornBuildingBurnoutConsequenceSummary.Empty;
    }
}

public sealed class NullTimberbornFireAlertSink : ITimberbornFireAlertSink
{
    public static readonly NullTimberbornFireAlertSink Instance = new();

    private NullTimberbornFireAlertSink()
    {
    }

    public void PublishAlert(TimberbornFireAlertEvent alertEvent)
    {
    }
}
