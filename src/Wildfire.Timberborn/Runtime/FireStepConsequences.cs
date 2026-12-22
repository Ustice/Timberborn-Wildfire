namespace Wildfire.Timberborn.Runtime;

// Both the player alerts and the step summary describe these same results.
internal struct FireStepConsequences
{
    private IReadOnlyList<int>? _buildingIgnitions;

    internal int GameplayCount { get; private set; }
    internal TimberbornBurnDamageApplySummary Damage { get; private set; }
    internal TimberbornCropBurnConsequenceSummary Crops { get; private set; }
    internal TimberbornTreeBurnConsequenceSummary Trees { get; private set; }
    internal TimberbornBuildingBurnoutConsequenceSummary Burnout { get; private set; }
    internal TimberbornStoredGoodBurnConsequenceSummary Storage { get; private set; }
    internal TimberbornStructureBurnDamageRollbackSummary Rollback { get; private set; }

    internal TimberbornExplosiveInfrastructureConsequenceSummary Explosives { get; private set; }
    internal TimberbornDetonatorFireSafetySummary Detonators { get; private set; }
    internal TimberbornTunnelFireSummary Tunnels { get; private set; }
    internal TimberbornPathInfrastructureFireSummary Paths { get; private set; }
    internal TimberbornPowerInfrastructureFireSummary Power { get; private set; }
    internal TimberbornWaterInfrastructureFireSummary Water { get; private set; }
    internal TimberbornAshFieldSummary Ash { get; private set; }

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
        result.Explosives = sinks.ExplosiveInfrastructureConsequenceSink.ApplyConsequences(tick, decisions);
        result.Detonators = sinks.DetonatorFireSafetySink.ApplyConsequences(tick, decisions);
        result.Tunnels = sinks.TunnelFireSink.ApplyConsequences(tick, decisions);
        result.Paths = sinks.PathInfrastructureFireSink.ApplyConsequences(tick, decisions);
        result.Power = sinks.PowerInfrastructureFireSink.ApplyConsequences(tick, decisions);
        result.Water = sinks.WaterInfrastructureFireSink.ApplyConsequences(tick, decisions);
        result.Ash = sinks.AshFieldSink.ApplyConsequences(tick, decisions);
        return result;
    }

    private void ReadCompleted(in TimberbornOwnedConsequenceBatchResult completed)
    {
        Damage = completed.Damage;
        Crops = completed.Crops;
        Trees = completed.Trees;
        Burnout = TimberbornBuildingBurnoutConsequenceSummary.Empty;
        Storage = DescribeOwnedStorage(completed.Storage);
        Rollback = TimberbornStructureBurnDamageRollbackSummary.Empty;
        _buildingIgnitions = completed.BuildingIgnitions;
    }

    private void ApplyLegacy(uint tick, TimberbornFireCellDeltaDecision[] decisions, TimberbornFireDeltaConsumerSinks sinks)
    {
        foreach (var decision in decisions)
        {
            if (!decision.ShouldApplyGameplayConsequence) continue;
            sinks.GameplayConsequenceSink.ApplyConsequence(TimberbornFireGameplayConsequence.FromDecision(tick, decision));
            GameplayCount++;
        }
        Damage = sinks.BurnDamageSink.ApplyDamage(tick, decisions);
        Crops = sinks.CropBurnConsequenceSink.ApplyConsequences(tick, decisions);
        Trees = sinks.TreeBurnConsequenceSink.ApplyConsequences(tick, decisions);
        Burnout = sinks.BuildingBurnoutConsequenceSink.ApplyConsequences(tick, decisions);
        Storage = sinks.StoredGoodBurnConsequenceSink.ApplyConsequences(tick, decisions);
        Rollback = sinks.StructureBurnDamageRollbackSink.ApplyConsequences(tick, decisions);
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

    internal TimberbornWorldConsequenceFeedbackInput Feedback(uint tick, int? focus)
    {
        int structures = Rollback.MatchedStructureCellCount;
        int buildings = Burnout.AppliedConsequenceCount + Rollback.ClosedStructureCount + Rollback.RepairEligibleCount +
            Paths.DamagedTargetCount + Paths.BlockedTargetCount +
            Power.DamagedTargetCount + Power.DisabledOrDisconnectedTargetCount + Water.DamagedTargetCount +
            Explosives.ArmedTargetCount + Explosives.TriggeredTargetCount + Detonators.DisabledTargetCount +
            Tunnels.UnstableTargetCount + Tunnels.DestructionDeferredCount;
        int resources = Crops.YieldLost + Crops.KilledCropCount + Trees.YieldLost + Trees.KilledTreeCount +
            Storage.DestroyedItemCount;
        int ash = Ash.SourceEventCount + Ash.NewAshCellCount + Ash.FertileAshCellCount + Ash.TaintedAshCellCount +
            Ash.DecayedAshCellCount + Ash.GrowthAppliedGrowableCount + Ash.GrowthSkippedTaintedCellCount;

        int count = (structures > 0 ? 1 : 0) + (buildings > 0 ? 1 : 0) + (resources > 0 ? 1 : 0) + (ash > 0 ? 1 : 0);
        var events = count == 0 ? Array.Empty<TimberbornWorldConsequenceFeedbackEvent>()
            : new TimberbornWorldConsequenceFeedbackEvent[count];
        int next = 0;
        if (structures > 0)
        {
            int targets = Math.Max(1, structures - Rollback.DuplicateStructureTargetSuppressedCount);
            string detail = targets == 1 ? "1 structure on fire" : $"{targets} structures on fire";
            events[next++] = new(TimberbornWorldConsequenceFeedbackClass.StructureOnFire,
                tick, structures, targets, focus, detail);
        }
        if (buildings > 0)
            events[next++] = new(TimberbornWorldConsequenceFeedbackClass.BuildingDamageClosure,
                tick, buildings, buildings, focus, "building damage/closure");
        if (resources > 0)
            events[next++] = new(TimberbornWorldConsequenceFeedbackClass.PlantCropResourceLoss,
                tick, resources, resources, Storage.LossCell ?? focus, "plant/crop/resource loss") { Loss = LossKinds() };
        if (ash > 0)
            events[next++] = new(TimberbornWorldConsequenceFeedbackClass.AshAftermath,
                tick, ash, ash, focus, "ash aftermath");

        return new(tick, events)
        {
            BuildingIgnitions = _buildingIgnitions is { Count: > 0 } cells ? cells : null
        };
    }

    private FireLoss LossKinds()
    {
        FireLoss losses = FireLoss.None;
        if (Trees.YieldLost > 0 || Trees.KilledTreeCount > 0) losses |= FireLoss.Trees;
        if (Crops.YieldLost > 0 || Crops.KilledCropCount > 0) losses |= FireLoss.Harvest;
        if (Storage.DestroyedItemCount > 0) losses |= FireLoss.Goods;
        return losses;
    }
}
