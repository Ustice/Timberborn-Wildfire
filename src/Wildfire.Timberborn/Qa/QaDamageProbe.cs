using Wildfire.Core;
using static Wildfire.Timberborn.Qa.TimberbornQaStimulusValues;

namespace Wildfire.Timberborn.Qa;

// Both registered owners and native targets need two distinct inputs.
// Prime the cell now and spend fuel on the next otherwise idle step.
internal sealed class QaDamageProbe
{
    private readonly ITimberbornFireChangeQueue _changes;
    private readonly ITimberbornFireLogSink _log;
    private FireSimChange? _pendingFuelSpend;

    internal QaDamageProbe(ITimberbornFireChangeQueue changes, ITimberbornFireLogSink log)
    {
        _changes = changes;
        _log = log;
    }

    internal void Reset() => _pendingFuelSpend = null;

    internal void PrepareTick()
    {
        if (_pendingFuelSpend is not { } change || _changes.RegisteredChangeCountSinceLastDispatch > 0) return;
        // The queue retains submitted inputs across dispatch retries.
        _changes.RegisterChange(change, "qa_burn_damage_spend");
        _pendingFuelSpend = null;
    }

    internal TimberbornQaDeltaStimulusResult Start(
        string selector, TimberbornQaBurnDamageProbeTarget target, string source)
    {
        var field = target.FieldTarget;
        FireSimChange primeChange = new(
            CellIndex: field.CellIndex,
            SetFuel: target.ProbeFuel,
            SetHeat: QaIgnitionHeat,
            SetFlammability: target.ProbeFlammability);
        ScheduleFuelSpend(source, primeChange, target.SpendFuel);
        _log.Info(
            "wildfire_timberborn_qa_burn_damage_spend_scheduled " +
            $"source={source} " +
            $"cell_index={field.CellIndex} " +
            $"target_material={field.MaterialClass} " +
            $"burn_damage_target_key={TimberbornLog.FormatToken(target.State.TargetKey.StableId)} " +
            $"burn_damage_spec_id={TimberbornLog.FormatToken(target.State.SpecId)} " +
            $"burn_damage_target_kind={target.State.TargetKind} " +
            $"remaining_capacity={target.State.RemainingCapacity} " +
            $"probe_fuel={target.ProbeFuel} " +
            $"spend_fuel={target.SpendFuel} " +
            "scheduled_changes=1");

        return new(selector, field.CellIndex, field.X, field.Y, field.Z,
            field.MaterialClass, field.CompanionTargetId, field.InitialCell,
            QaIgnitionHeat, QueuedHeatChangeCount: 2,
            BurnDamageTargetKey: target.State.TargetKey.StableId,
            BurnDamageSpecId: target.State.SpecId,
            BurnDamageTargetKind: target.State.TargetKind,
            BurnDamageRemainingCapacity: target.State.RemainingCapacity,
            BurnDamageProbeFuel: target.ProbeFuel,
            BurnDamageSpendFuel: target.SpendFuel);
    }

    internal TimberbornQaDeltaStimulusResult Start(TimberbornQaDirectConsequenceTarget target)
    {
        const string source = "qa_direct_consequence_target_stimulus";
        FireSimChange primeChange = new(
            CellIndex: target.CellIndex,
            SetFuel: QaIgnitionFuel,
            SetHeat: QaIgnitionHeat,
            SetFlammability: QaIgnitionFlammability);
        ScheduleFuelSpend(source, primeChange, (byte)Math.Max(0, QaIgnitionFuel - 1));
        _log.Info(
            "wildfire_timberborn_qa_direct_consequence_target_stimulus_scheduled " +
            $"source={source} " +
            $"cell_index={target.CellIndex} " +
            $"target_kind={TimberbornLog.FormatToken(target.Kind)} " +
            $"stable_id={TimberbornLog.FormatToken(target.StableId)} " +
            $"scanned_cells={target.ScannedCellCount} " +
            "scheduled_changes=1");

        return new(target.Kind, target.CellIndex, target.X, target.Y, target.Z,
            WildfireMaterialClass.Infrastructure, CompanionTargetId: 0, target.InitialCell,
            QaIgnitionHeat, QueuedHeatChangeCount: 2,
            DirectTargetKind: target.Kind,
            DirectTargetStableId: target.StableId,
            DirectTargetScannedCellCount: target.ScannedCellCount);
    }

    private void ScheduleFuelSpend(string source, FireSimChange initial, byte remainingFuel)
    {
        _changes.RegisterChange(initial, source, shouldLog: false);
        _pendingFuelSpend = initial with { SetFuel = remainingFuel };
        _changes.LogRegisteredChanges(source, 1);
    }
}
