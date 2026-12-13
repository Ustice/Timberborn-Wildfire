using Timberborn.BlueprintSystem;
using Timberborn.DuplicationSystem;
using Timberborn.Persistence;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Automation;

public sealed record WildfireHeatSensorSpec : ComponentSpec;

public enum HeatScope { Exposed, IncludingGround }

public sealed class HeatSensor : FieldSensor, IDuplicable<HeatSensor>
{
    private static readonly PropertyKey<int> ReadingKey = new("Reading");
    private static readonly PropertyKey<int> ExposedKey = new("Exposed");
    private static readonly PropertyKey<HeatScope> ScopeKey = new("Scope");
    private readonly Func<int, int, int, bool> _buried;
    private int? _includingGround, _exposed;

    public HeatSensor(FireSafetyField field, ITerrainService terrain)
        : base(field, new("Wildfire.HeatSensor"), LocalReadings.MaximumHeat, 6) => _buried = terrain.Buried;

    public HeatScope Scope { get; private set; } = HeatScope.Exposed;
    public override int? Measurement => Scope == HeatScope.Exposed ? _exposed : _includingGround;

    public void SelectScope(HeatScope scope)
    {
        Scope = scope;
        Publish();
    }

    public void DuplicateFrom(HeatSensor source)
    {
        Scope = source.Scope;
        Configure(source.Mode, source.Threshold);
    }

    protected override void ClearReading() => _exposed = _includingGround = null;

    protected override void Read(FireFieldObservation field, FireGrid grid, Vector3Int position) =>
        (_exposed, _includingGround) = LocalReadings.HeatPeaks(grid, field.Cells, position.x, position.y, position.z, _buried);

    protected override void SaveInstrument(IObjectSaver state)
    {
        state.Set(ScopeKey, Scope);
        if (_includingGround is int all) state.Set(ReadingKey, all);
        if (_exposed is int exposed) state.Set(ExposedKey, exposed);
    }

    protected override void LoadInstrument(IObjectLoader state)
    {
        // Existing circuits used all cells. Keep their comparison and initial
        // signal intact even before Timberborn restores the terrain and fire.
        Scope = state.Has(ScopeKey) ? state.Get(ScopeKey) : HeatScope.IncludingGround;
        _includingGround = SavedReading(state, ReadingKey);
        _exposed = SavedReading(state, ExposedKey);
    }
}
