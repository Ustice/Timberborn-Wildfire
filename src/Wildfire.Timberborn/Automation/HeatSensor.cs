using Timberborn.BlueprintSystem;
using Timberborn.DuplicationSystem;
using Timberborn.Persistence;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Automation;

public sealed record WildfireHeatSensorSpec : ComponentSpec;

public enum HeatScope { Exposed, IncludingGround, Flame }

public sealed class HeatSensor : FieldSensor, IDuplicable<HeatSensor>
{
    private static readonly PropertyKey<int> ReadingKey = new("Reading");
    private static readonly PropertyKey<int> ExposedKey = new("Exposed");
    private static readonly PropertyKey<int> FlameKey = new("Flame");
    private static readonly PropertyKey<int> OtherThresholdKey = new("OtherThreshold");
    private static readonly PropertyKey<HeatScope> ScopeKey = new("Scope");
    private readonly Func<int, int, int, bool> _buried;
    private int? _includingGround, _exposed, _flame;
    private int _otherThreshold = 1;

    public HeatSensor(FireSafetyField field, ITerrainService terrain)
        : base(field, new("Wildfire.HeatSensor"), LocalReadings.MaximumHeat, 6) => _buried = terrain.Buried;

    public HeatScope Scope { get; private set; } = HeatScope.Exposed;
    public override int Maximum => Scope == HeatScope.Flame ? LocalReadings.MaximumFlame : base.Maximum;
    public override int? Measurement => Scope switch
    {
        HeatScope.Exposed => _exposed,
        HeatScope.IncludingGround => _includingGround,
        HeatScope.Flame => _flame,
        _ => null
    };

    public void SelectScope(HeatScope scope)
    {
        // Both heat scopes share one threshold. Keep the separate 0–7 flame setting
        // when switching back so a heat threshold above 7 survives a round trip.
        int threshold = Threshold;
        if ((scope == HeatScope.Flame) != (Scope == HeatScope.Flame))
            (threshold, _otherThreshold) = (_otherThreshold, threshold);
        Scope = scope;
        Configure(Mode, threshold);
    }

    public void DuplicateFrom(HeatSensor source)
    {
        Scope = source.Scope;
        _otherThreshold = source._otherThreshold;
        Configure(source.Mode, source.Threshold);
    }

    protected override void ClearReading() => _flame = _exposed = _includingGround = null;

    protected override void Read(FireFieldObservation field, FireGrid grid, Vector3Int position) =>
        (_exposed, _includingGround, _flame) = LocalReadings.ThermalPeaks(grid, field.Cells, position.x, position.y, position.z, _buried);

    protected override void SaveInstrument(IObjectSaver state)
    {
        state.Set(ScopeKey, Scope);
        state.Set(OtherThresholdKey, _otherThreshold);
        if (_flame is int flame) state.Set(FlameKey, flame);
        if (_includingGround is int all) state.Set(ReadingKey, all);
        if (_exposed is int exposed) state.Set(ExposedKey, exposed);
    }

    protected override void LoadInstrument(IObjectLoader state)
    {
        // Existing circuits used all cells. Keep their comparison and initial
        // signal intact even before Timberborn restores the terrain and fire.
        Scope = state.Has(ScopeKey) ? state.Get(ScopeKey) : HeatScope.IncludingGround;
        _includingGround = SavedReading(state, ReadingKey, LocalReadings.MaximumHeat);
        _exposed = SavedReading(state, ExposedKey, LocalReadings.MaximumHeat);
        _flame = SavedReading(state, FlameKey, LocalReadings.MaximumFlame);
        _otherThreshold = Scope == HeatScope.Flame
            ? SavedReading(state, OtherThresholdKey, LocalReadings.MaximumHeat) ?? 6
            : SavedReading(state, OtherThresholdKey, LocalReadings.MaximumFlame) ?? 1;
    }
}
