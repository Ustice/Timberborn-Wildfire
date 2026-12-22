namespace Wildfire.Timberborn.Runtime;

// Both the player alerts and the step summary describe these same results.
internal struct FireStepConsequences
{
    private IReadOnlyList<int>? _buildingIgnitions;

    private int _gameplayCount;
    private TimberbornBurnDamageApplySummary _damage;
    private TimberbornCropBurnConsequenceSummary _crops;
    private TimberbornTreeBurnConsequenceSummary _trees;
    private TimberbornBuildingBurnoutConsequenceSummary _burnout;
    private TimberbornStoredGoodBurnConsequenceSummary _storage;
    private TimberbornStructureBurnDamageRollbackSummary _rollback;

    private TimberbornExplosiveInfrastructureConsequenceSummary _explosives;
    private TimberbornDetonatorFireSafetySummary _detonators;
    private TimberbornTunnelFireSummary _tunnels;
    private TimberbornPathInfrastructureFireSummary _paths;
    private TimberbornPowerInfrastructureFireSummary _power;
    private TimberbornWaterInfrastructureFireSummary _water;
    private TimberbornAshFieldSummary _ash;

    internal static FireStepConsequences Apply(uint tick, TimberbornFireCellDeltaDecision[] decisions,
        TimberbornFireDeltaConsumerSinks sinks, in TimberbornOwnedConsequenceBatchResult? owned)
    {
        // A completed delivery already changed the buildings, plants and stock.
        // Only the legacy path may ask sinks to apply those changes here.
        var result = new FireStepConsequences();
        if (owned is { } completed)
            result.ReadCompleted(completed);
        else
            result.ApplyLegacy(tick, decisions, sinks);

        // Infrastructure and ash still run on both paths, even on empty steps.
        result._explosives = sinks.ExplosiveInfrastructureConsequenceSink.ApplyConsequences(tick, decisions);
        result._detonators = sinks.DetonatorFireSafetySink.ApplyConsequences(tick, decisions);
        result._tunnels = sinks.TunnelFireSink.ApplyConsequences(tick, decisions);
        result._paths = sinks.PathInfrastructureFireSink.ApplyConsequences(tick, decisions);
        result._power = sinks.PowerInfrastructureFireSink.ApplyConsequences(tick, decisions);
        result._water = sinks.WaterInfrastructureFireSink.ApplyConsequences(tick, decisions);
        result._ash = sinks.AshFieldSink.ApplyConsequences(tick, decisions);
        return result;
    }

    private void ReadCompleted(in TimberbornOwnedConsequenceBatchResult completed)
    {
        _damage = completed.Damage;
        _crops = completed.Crops;
        _trees = completed.Trees;
        _burnout = TimberbornBuildingBurnoutConsequenceSummary.Empty;
        _storage = DescribeOwnedStorage(completed.Storage);
        _rollback = TimberbornStructureBurnDamageRollbackSummary.Empty;
        _buildingIgnitions = completed.BuildingIgnitions;
    }

    private void ApplyLegacy(uint tick, TimberbornFireCellDeltaDecision[] decisions, TimberbornFireDeltaConsumerSinks sinks)
    {
        foreach (var decision in decisions)
        {
            if (!decision.ShouldApplyGameplayConsequence) continue;
            sinks.GameplayConsequenceSink.ApplyConsequence(TimberbornFireGameplayConsequence.FromDecision(tick, decision));
            _gameplayCount++;
        }
        _damage = sinks.BurnDamageSink.ApplyDamage(tick, decisions);
        _crops = sinks.CropBurnConsequenceSink.ApplyConsequences(tick, decisions);
        _trees = sinks.TreeBurnConsequenceSink.ApplyConsequences(tick, decisions);
        _burnout = sinks.BuildingBurnoutConsequenceSink.ApplyConsequences(tick, decisions);
        _storage = sinks.StoredGoodBurnConsequenceSink.ApplyConsequences(tick, decisions);
        _rollback = sinks.StructureBurnDamageRollbackSink.ApplyConsequences(tick, decisions);
    }

    private static TimberbornStoredGoodBurnConsequenceSummary DescribeOwnedStorage(TimberbornOwnedStorageEffectSummary storage)
        => TimberbornStoredGoodBurnConsequenceSummary.Empty with
        {
            LossCell = storage.LossCell,
            DestroyedItemCount = storage.DestroyedItems,
            HazardousGoodCount = storage.HazardousItems,
            ExplosiveBlastTriggeredCount = storage.ExplosiveBlasts,
            ContaminationPulseCellCount = storage.ContaminationPulseCells,
            UnknownResourceCount = storage.UnknownResources,
            SkippedNonBurnableItemCount = storage.NonBurnableItems,
        };

    internal readonly TimberbornFireDeltaConsumerSummary Summarize(
        uint tick, TimberbornFireCellDeltaDecision[] decisions, (int Updates, int Total) cells,
        (int Events, int Failures) effects, int alerts)
        => TimberbornFireDeltaConsumerSummary.FromDecisions(
            tick, decisions, cells.Updates, cells.Total, effects.Events, effects.Failures,
            _gameplayCount, _burnout, _rollback, _damage, _crops, _trees, _storage,
            _explosives, _detonators, _tunnels, _paths, _power, _water, _ash, alerts);

    internal readonly TimberbornWorldConsequenceFeedbackInput Feedback(uint tick, int? focus)
    {
        int structures = _rollback.MatchedStructureCellCount;
        int buildings = _burnout.AppliedConsequenceCount + _rollback.ClosedStructureCount + _rollback.RepairEligibleCount +
            _paths.DamagedTargetCount + _paths.BlockedTargetCount +
            _power.DamagedTargetCount + _power.DisabledOrDisconnectedTargetCount + _water.DamagedTargetCount +
            _explosives.ArmedTargetCount + _explosives.TriggeredTargetCount + _detonators.DisabledTargetCount +
            _tunnels.UnstableTargetCount + _tunnels.DestructionDeferredCount;
        int resources = _crops.YieldLost + _crops.KilledCropCount + _trees.YieldLost + _trees.KilledTreeCount +
            _storage.DestroyedItemCount;
        int ash = _ash.SourceEventCount + _ash.NewAshCellCount + _ash.FertileAshCellCount + _ash.TaintedAshCellCount +
            _ash.DecayedAshCellCount + _ash.GrowthAppliedGrowableCount + _ash.GrowthSkippedTaintedCellCount;

        int count = (structures > 0 ? 1 : 0) + (buildings > 0 ? 1 : 0) + (resources > 0 ? 1 : 0) + (ash > 0 ? 1 : 0);
        var events = count == 0 ? Array.Empty<TimberbornWorldConsequenceFeedbackEvent>()
            : new TimberbornWorldConsequenceFeedbackEvent[count];
        int next = 0;
        if (structures > 0)
        {
            int targets = Math.Max(1, structures - _rollback.DuplicateStructureTargetSuppressedCount);
            string detail = targets == 1 ? "1 structure on fire" : $"{targets} structures on fire";
            events[next++] = new(TimberbornWorldConsequenceFeedbackClass.StructureOnFire,
                tick, structures, targets, focus, detail);
        }
        if (buildings > 0)
            events[next++] = new(TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure,
                tick, buildings, buildings, focus, "building damage/closure");
        if (resources > 0)
            events[next++] = new(TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss,
                tick, resources, resources, _storage.LossCell ?? focus, "plant/crop/resource loss") { Loss = LossKinds() };
        if (ash > 0)
            events[next++] = new(TimberbornWorldConsequenceFeedbackClass.AshAftermath,
                tick, ash, ash, focus, "ash aftermath");

        return new(tick, events)
        {
            BuildingIgnitions = _buildingIgnitions is { Count: > 0 } cells ? cells : null
        };
    }

    private readonly FireLoss LossKinds()
    {
        FireLoss losses = FireLoss.None;
        if (_trees.YieldLost > 0 || _trees.KilledTreeCount > 0) losses |= FireLoss.Trees;
        if (_crops.YieldLost > 0 || _crops.KilledCropCount > 0) losses |= FireLoss.Harvest;
        if (_storage.DestroyedItemCount > 0) losses |= FireLoss.Goods;
        return losses;
    }
}
