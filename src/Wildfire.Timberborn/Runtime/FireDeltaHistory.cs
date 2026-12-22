namespace Wildfire.Timberborn.Runtime;

// Diagnostics may be read many steps after a fire. Keep each observation's
// counts together with the tick that produced them.
internal struct FireDeltaHistory
{
    internal (uint Tick, int Count) Water { get; private set; }
    internal (uint Tick, int Count) Burnout { get; private set; }
    internal (uint Tick, int Targets, int Damage) Burns { get; private set; }
    internal RollbackObservation Rollback { get; private set; }

    internal void Observe(in TimberbornFireDeltaConsumerSummary step)
    {
        if (step.WaterChangedCount > 0)
            Water = (step.Tick, step.WaterChangedCount);
        if (step.BuildingBurnoutAppliedConsequenceCount > 0)
            Burnout = (step.Tick, step.BuildingBurnoutAppliedConsequenceCount);
        if (step.BurnDamageAppliedTargetCount > 0 || step.BurnDamageTotalDamageApplied > 0)
            Burns = (step.Tick, step.BurnDamageAppliedTargetCount, step.BurnDamageTotalDamageApplied);

        var incoming = new RollbackObservation(step.Tick,
            step.StructureBurnDamageRollbackUnfinishedStageCount,
            step.StructureBurnDamageRollbackConstructionPhaseEnteredCount,
            step.StructureBurnDamageRollbackTotalDamageApplied);
        if (incoming.Supersedes(Rollback)) Rollback = incoming;
    }

    internal readonly record struct RollbackObservation(uint Tick, int Unfinished, int Construction, int Damage)
    {
        private enum Evidence { None, UnfinishedStage, AppliedDamage, EnteredConstruction }

        private Evidence Strength => this switch
        {
            { Construction: > 0 } => Evidence.EnteredConstruction,
            { Damage: > 0 } => Evidence.AppliedDamage,
            { Unfinished: > 0 } => Evidence.UnfinishedStage,
            _ => Evidence.None
        };

        // Retain the strongest evidence of rollback. The latest step wins a tie.
        internal bool Supersedes(RollbackObservation previous) =>
            Strength != Evidence.None && Strength >= previous.Strength;
    }
}
