using static Wildfire.Timberborn.Beavers.TimberbornBeaverFieldBehaviorAction;

namespace Wildfire.Timberborn.Beavers;

// One location per fire step. Keep the first most severe new reaction in
// dispatch order, with contaminated smoke winning a tie at the same severity.
internal readonly record struct SmokeWarning(int X, int Y, int Z, bool Choking, bool Toxic, int Count)
{
    internal string MessageKey => (Choking, Toxic) switch
    {
        (true, true) => "Wildfire.Smoke.ChokingToxic",
        (true, false) => "Wildfire.Smoke.Choking",
        (false, true) => "Wildfire.Smoke.CoughingToxic",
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
        bool stronger = choking != Choking ? choking : toxic && !Toxic;
        return Count == 0 || stronger
            ? new(applied.X, applied.Y, applied.Z, choking, toxic, Count + 1)
            : this with { Count = Count + 1 };
    }
}
