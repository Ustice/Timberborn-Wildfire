using Timberborn.BlueprintSystem;
using Timberborn.DuplicationSystem;
using Timberborn.Persistence;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Automation;

public sealed record WildfireHeatSensorSpec : ComponentSpec;

public sealed class HeatSensor : FieldSensor, IDuplicable<HeatSensor>
{
    private static readonly PropertyKey<int> ReadingKey = new("Reading");
    private int? _heat;

    public HeatSensor(FireSafetyField field) : base(field, new("Wildfire.HeatSensor"), LocalReadings.MaximumHeat, 6) { }

    public override int? Measurement => _heat;
    public void DuplicateFrom(HeatSensor source) => Configure(source.Mode, source.Threshold);

    protected override void ClearReading() => _heat = null;
    protected override void Read(FireFieldObservation field, FireGrid grid, Vector3Int position) =>
        _heat = LocalReadings.PeakHeat(grid, field.Cells, position.x, position.y, position.z);

    protected override void SaveInstrument(IObjectSaver state)
    {
        if (_heat is int reading) state.Set(ReadingKey, reading);
    }

    protected override void LoadInstrument(IObjectLoader state) => _heat = SavedReading(state, ReadingKey);
}
