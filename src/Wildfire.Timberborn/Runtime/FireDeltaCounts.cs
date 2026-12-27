namespace Wildfire.Timberborn.Runtime;

// Count the frozen input before any sink runs. The first alert in delivery
// order also supplies the camera target for consequence feedback.
internal struct FireDeltaCounts
{
    internal int Changed { get; private set; }
    internal int Started { get; private set; }
    internal int Stopped { get; private set; }
    internal int Depleted { get; private set; }
    internal int HeatChanged { get; private set; }
    internal int WaterChanged { get; private set; }
    internal int MaxHeat { get; private set; }
    internal int? FirstAlertCell { get; private set; }

    internal void Observe(in TimberbornFireCellDeltaDecision decision)
    {
        if (Changed == 0 || decision.NewHeat > MaxHeat) MaxHeat = decision.NewHeat;
        Changed++;
        if (decision.StartedBurning) Started++;
        if (decision.StoppedBurning) Stopped++;
        if (decision.FuelDepleted) Depleted++;
        if (decision.HeatChanged) HeatChanged++;
        if (decision.WaterChanged) WaterChanged++;
        if (decision.ShouldEmitAlert) FirstAlertCell ??= decision.CellIndex;
    }
}
