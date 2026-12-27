using Timberborn.BlueprintSystem;
using Timberborn.DuplicationSystem;
using Timberborn.Persistence;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Automation;

public sealed record WildfireAirQualitySensorSpec : ComponentSpec;

public enum AirMetric { Smoke, Contamination }

public sealed class AirQualitySensor : FieldSensor, IDuplicable<AirQualitySensor>
{
    private static readonly PropertyKey<AirMetric> MetricKey = new("Metric");
    private static readonly PropertyKey<int> SmokeKey = new("Smoke");
    private static readonly PropertyKey<int> ContaminationKey = new("Contamination");

    public AirQualitySensor(FireSafetyField field)
        : base(field, new("Wildfire.AirQualitySensor"), LocalReadings.MaximumSmoke, 3) { }

    public AirMetric Metric { get; private set; }
    public (int Smoke, int Contamination)? Readings { get; private set; }
    public override int? Measurement => Metric == AirMetric.Smoke ? Readings?.Smoke : Readings?.Contamination;

    public void SelectMetric(AirMetric metric)
    {
        Metric = metric;
        Sample();
    }

    public void DuplicateFrom(AirQualitySensor source)
    {
        // Copy only settings. A single publication avoids a transient signal
        // from applying the new metric to the old comparison.
        Metric = source.Metric;
        Configure(source.Mode, source.Threshold);
    }

    protected override void ClearReading() => Readings = null;
    protected override void Read(FireFieldObservation field, FireGrid grid, Vector3Int position) =>
        Readings = LocalReadings.AirQuality(grid, field.TransportFields, position.x, position.y, position.z);

    protected override void SaveInstrument(IObjectSaver state)
    {
        state.Set(MetricKey, Metric);
        if (Readings is not { } pair) return;
        state.Set(SmokeKey, pair.Smoke);
        state.Set(ContaminationKey, pair.Contamination);
    }

    protected override void LoadInstrument(IObjectLoader state)
    {
        Metric = state.Get(MetricKey);
        if (SavedReading(state, SmokeKey, Maximum) is int smoke && SavedReading(state, ContaminationKey, Maximum) is int taint)
            Readings = (smoke, taint);
    }
}
