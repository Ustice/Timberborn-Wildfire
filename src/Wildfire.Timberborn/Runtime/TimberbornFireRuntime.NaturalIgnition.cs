using Timberborn.EntitySystem;
using Timberborn.Localization;
using Wildfire.Timberborn.Ignition;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornFireRuntime
{
    internal Audio.ScoreEvents TakeScoreEvents() => _playerFireAlerts.TakeScoreEvents();

    internal bool SentWarningAt(uint tick) => _playerFireAlerts.SentWarningAt(tick);

    internal void ExpectNaturalIgnition(uint tick, int cell, NaturalIgnitionSource source)
    {
        // Capture the name before consequences can remove the source. No
        // notification is sent until the simulator actually reports a flame.
        try
        {
            string? key = source.GetComponent<LabeledEntitySpec>()?.DisplayNameLocKey;
            _playerFireAlerts.ExpectNaturalIgnition(tick, cell, DescribeSpark(_loc, source.Kind, key),
                source.Kind == NaturalIgnitionKind.FireUsingBuilding);
        }
        catch (Exception failure)
        {
            // Label failures must not interrupt a queued simulation input.
            _logSink.Warning($"wildfire_spark_label_failed cell={cell} error={failure.GetType().Name}");
        }
    }

    internal static string DescribeSpark(ILoc loc, NaturalIgnitionKind kind, string? key)
    {
        bool plant = kind == NaturalIgnitionKind.DeadVegetation;
        string? name = string.IsNullOrWhiteSpace(key) ? null : loc.T(key);
        if (string.IsNullOrWhiteSpace(name) || name == key)
            return loc.T(plant ? "Wildfire.Spark.DeadAlert" : "Wildfire.Spark.WorkshopAlert");
        return loc.T(plant ? "Wildfire.Spark.NamedDeadAlert" : "Wildfire.Spark.NamedWorkshopAlert", name);
    }
}
