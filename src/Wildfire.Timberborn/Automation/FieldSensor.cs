using Timberborn.Automation;
using Timberborn.AutomationBuildings;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Automation;

/// <summary>Sample the shared fire field. Connections, signal evaluation and consumers belong to Timberborn.</summary>
public abstract class FieldSensor : BaseComponent, IAwakableComponent, ISamplingTransmitter, IPersistentEntity
{
    private static readonly PropertyKey<int> ThresholdKey = new("Threshold");
    private static readonly PropertyKey<NumericComparisonMode> ModeKey = new("Mode");
    private readonly FireSafetyField _field;
    private readonly ComponentKey _key;
    private BlockObject _block = null!;
    private OwnedStructureFireStatus _status = null!;
    private Automator _output = null!;
    private long _revision = -1;

    protected FieldSensor(FireSafetyField field, ComponentKey key, int maximum, int threshold)
    {
        _field = field;
        _key = key;
        Maximum = maximum;
        Threshold = threshold;
    }

    public abstract int? Measurement { get; }
    public virtual int Maximum { get; }
    public int Threshold { get; private set; }
    public NumericComparisonMode Mode { get; private set; } = NumericComparisonMode.GreaterOrEqual;

    public void Awake()
    {
        _block = GetComponent<BlockObject>();
        _status = GetComponent<OwnedStructureFireStatus>();
        _output = GetComponent<Automator>();
    }

    public void Sample()
    {
        // PostLoadEntity samples before the compute field exists. Retain the last
        // reading while loading so an active circuit doesn't pulse off and back on.
        if (Measurement.HasValue && _revision == -1 && _field.Initializing)
        {
            Publish();
            return;
        }
        // Heat closes workplaces to beavers. An intact unmanned instrument
        // must still report the hazard when the plume reaches its own tile.
        if (!_block.IsFinished || !_block.Positioned || _status.Damaged ||
            !_field.ResponseEnabled || !_field.TryObserve(out var observation))
        {
            ClearReading();
            _revision = -1;
        }
        else if (_revision != _field.Revision)
        {
            Read(observation, new(observation.Width, observation.Height, observation.Depth), _block.Coordinates);
            _revision = _field.Revision;
        }
        Publish();
    }

    public void Configure(NumericComparisonMode mode, int threshold)
    {
        Mode = mode;
        Threshold = Math.Clamp(threshold, 0, Maximum);
        // A paused save can lack a newly selected reading. Sample once after
        // applying all settings, including when copying from another sensor.
        Sample();
    }

    // Missing data must never count as a low reading when a player chooses "<".
    private void Publish() => _output.SetState(Measurement is int value && Mode.Evaluate(value, Threshold));

    public void Save(IEntitySaver saver)
    {
        var state = saver.GetComponent(_key);
        state.Set(ThresholdKey, Threshold);
        state.Set(ModeKey, Mode);
        SaveInstrument(state);
    }

    public void Load(IEntityLoader loader)
    {
        if (!loader.TryGetComponent(_key, out var state)) return;
        LoadInstrument(state); // The selected measurement determines the threshold range.
        Threshold = Math.Clamp(state.Get(ThresholdKey), 0, Maximum);
        Mode = state.Get(ModeKey);
    }

    protected static int? SavedReading(IObjectLoader state, PropertyKey<int> key, int maximum)
    {
        if (!state.Has(key)) return null;
        int value = state.Get(key);
        return value >= 0 && value <= maximum ? value : null;
    }

    protected abstract void ClearReading();
    protected abstract void Read(FireFieldObservation field, FireGrid grid, Vector3Int position);
    protected abstract void SaveInstrument(IObjectSaver state);
    protected abstract void LoadInstrument(IObjectLoader state);
}
