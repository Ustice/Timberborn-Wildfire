using static Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorAction;

namespace Wildfire.Timberborn.Beavers;

internal enum RespiratoryHazard { Smoke, ContaminatedSmoke, Steam }

// One location per fire step. Keep the first most severe new reaction in
// dispatch order, with contaminated smoke winning a tie at the same severity.
internal readonly record struct SmokeWarning(int X, int Y, int Z, bool Choking, RespiratoryHazard Hazard, int Count)
{
    internal string MessageKey => (Choking, Hazard) switch
    {
        (true, RespiratoryHazard.ContaminatedSmoke) => "Wildfire.Smoke.ChokingContaminated",
        (false, RespiratoryHazard.ContaminatedSmoke) => "Wildfire.Smoke.CoughingContaminated",
        (true, RespiratoryHazard.Steam) => "Wildfire.Smoke.ChokingSteam",
        (false, RespiratoryHazard.Steam) => "Wildfire.Smoke.CoughingSteam",
        (true, _) => "Wildfire.Smoke.Choking",
        _ => "Wildfire.Smoke.Coughing"
    };

    internal SmokeWarning Include(TimberbornBeaverFieldBehaviorDecision applied,
        TimberbornBeaverFieldBehaviorStateEntry? prior)
    {
        bool choking = applied.Action == ChokingWorkSlowdown;
        if (!choking && applied.Action != CoughingWorkSlowdown) return this;
        bool toxic = applied.Variant == TimberbornBeaverFieldBehaviorVariant.ToxicSmoke;
        if (prior is { IsExposed: true })
        {
            if (prior.LastAction == ChokingWorkSlowdown && !choking) return this;
            if (prior.LastAction == applied.Action &&
                (!toxic || prior.LastVariant == TimberbornBeaverFieldBehaviorVariant.ToxicSmoke)) return this;
        }
        // Dense clean smoke also accrues the higher dose. Only describe
        // contamination when the sampled field establishes it.
        var hazard = HazardAt(applied);
        bool stronger = choking != Choking ? choking :
            hazard == RespiratoryHazard.ContaminatedSmoke && hazard != Hazard;
        return Count == 0 || stronger
            ? new(applied.X, applied.Y, applied.Z, choking, hazard, Count + 1)
            : this with { Count = Count + 1 };
    }

    private static RespiratoryHazard HazardAt(TimberbornBeaverFieldBehaviorDecision applied)
    {
        if (applied.ContaminatedSmokeCells > 0) return RespiratoryHazard.ContaminatedSmoke;
        if (applied.RespiratoryExposureCells > 0) return RespiratoryHazard.Smoke;
        // With no smoke above the respiratory threshold, only the
        // contamination channel can have crossed the higher toxic threshold.
        return applied.ToxicExposureCells > 0 ? RespiratoryHazard.ContaminatedSmoke : RespiratoryHazard.Steam;
    }
}
