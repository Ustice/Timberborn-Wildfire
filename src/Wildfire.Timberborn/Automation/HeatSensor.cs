using Timberborn.Automation;
using Timberborn.AutomationBuildings;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.DuplicationSystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Automation;

public sealed record WildfireHeatSensorSpec : ComponentSpec;

/// <summary>Publish one measurement. Connections, evaluation and consumers belong to Timberborn.</summary>
public sealed class HeatSensor : BaseComponent, IAwakableComponent,
    ISamplingTransmitter, IPersistentEntity, IDuplicable<HeatSensor>
{
    private readonly FireSafetyField _field;

    public HeatSensor(FireSafetyField field)
    {
        _field = field;
    }

    private static readonly ComponentKey Key = new("Wildfire.HeatSensor");
    private static readonly PropertyKey<int> ReadingKey = new("Reading");
    private static readonly PropertyKey<int> ThresholdKey = new("Threshold");
    private static readonly PropertyKey<NumericComparisonMode> ModeKey = new("Mode");
    private BlockObject _block = null!;
    private OwnedStructureFireStatus _status = null!;
    private Automator _output = null!;
    private long _revision = -1;

    public int? Measurement { get; private set; }
    public int Threshold { get; private set; } = 6;
    public NumericComparisonMode Mode { get; private set; } = NumericComparisonMode.GreaterOrEqual;

    public void Awake()
    {
        _block = GetComponent<BlockObject>();
        _status = GetComponent<OwnedStructureFireStatus>();
        _output = GetComponent<Automator>();
    }

    public void Sample()
    {
        // Native automation samples during PostLoadEntity, before the compute field exists.
        // Preserve the last sampled input through that boundary, including on a paused load.
        if (Measurement.HasValue && _revision == -1 && _field.Initializing)
        {
            Publish();
            return;
        }
        if (!_block.IsFinished || !_block.Positioned || _status.Damaged || _status.Dangerous ||
            !_field.ResponseEnabled || !_field.TryObserve(out var observation))
        {
            Measurement = null;
            _revision = -1;
        }
        else if (_revision != _field.Revision)
        {
            var p = _block.Coordinates;
            var grid = new FireGrid(observation.Width, observation.Height, observation.Depth);
            Measurement = LocalReadings.PeakHeat(grid, observation.Cells, p.x, p.y, p.z);
            _revision = _field.Revision;
        }
        Publish();
    }

    public void Configure(NumericComparisonMode mode, int threshold)
    {
        Mode = mode;
        Threshold = Math.Clamp(threshold, 0, LocalReadings.MaximumHeat);
        Publish();
    }

    // Missing data must never count as a low reading when a player chooses "<".
    private void Publish() => _output.SetState(Measurement is int heat && Mode.Evaluate(heat, Threshold));

    public void DuplicateFrom(HeatSensor source) => Configure(source.Mode, source.Threshold);

    public void Save(IEntitySaver saver)
    {
        var state = saver.GetComponent(Key);
        state.Set(ThresholdKey, Threshold);
        state.Set(ModeKey, Mode);
        if (Measurement is int reading) state.Set(ReadingKey, reading);
    }

    public void Load(IEntityLoader loader)
    {
        if (!loader.TryGetComponent(Key, out var state)) return;
        Threshold = Math.Clamp(state.Get(ThresholdKey), 0, LocalReadings.MaximumHeat);
        Mode = state.Get(ModeKey);
        if (state.Has(ReadingKey) && state.Get(ReadingKey) is >= 0 and <= LocalReadings.MaximumHeat)
            Measurement = state.Get(ReadingKey);
    }
}
