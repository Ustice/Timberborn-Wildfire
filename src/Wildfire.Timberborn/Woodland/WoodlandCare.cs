using Timberborn.Forestry;
using Timberborn.SingletonSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Woodland;

// Settle all changes together so losing one overlapping crew never resets care.
public sealed class WoodlandCare : ILoadableSingleton, IUnloadableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly EventBus _events;
    private readonly IDayNightCycle _day;
    private readonly WorkingHoursManager _hours;

    private readonly Dictionary<Vector3Int, WoodlandPlant> _plants = new();
    private readonly List<WoodlandPost> _posts = new();
    private readonly HashSet<WoodlandPlant> _changed = new();
    private readonly HashSet<WoodlandPlant> _pending = new();
    private readonly HashSet<Vector3Int> _managed = new();
    private TimberbornComputeFireSimulator? _published;
    private bool _dirty;
    private bool _cuttingChanged;

    public WoodlandCare(TimberbornFireRuntime runtime, EventBus events,
        IDayNightCycle day, WorkingHoursManager hours)
    {
        _runtime = runtime;
        _events = events;
        _day = day;
        _hours = hours;
    }

    internal int RequiredSteps { get; private set; }

    public void Load()
    {
        _events.Register(this);
        _runtime.PreparingFireTick += Prepare;
        _runtime.CompletedFireTick += Complete;
    }

    public void Unload()
    {
        _runtime.PreparingFireTick -= Prepare;
        _runtime.CompletedFireTick -= Complete;
        _events.Unregister(this);
        _plants.Clear();
        _posts.Clear();
        _changed.Clear();
        _pending.Clear();
        _managed.Clear();
        _published = null;
    }

    internal void Add(WoodlandPost post) => _posts.Add(post);
    internal void Remove(WoodlandPost post) => _posts.Remove(post);

    internal void Add(WoodlandPlant plant)
    {
        if (_plants.TryGetValue(plant.Position, out var previous)) Remove(previous);
        _plants.Add(plant.Position, plant);
        _changed.Add(plant);
    }

    internal void Remove(WoodlandPlant plant)
    {
        if (!_plants.TryGetValue(plant.Position, out var current) || current != plant) return;
        _plants.Remove(plant.Position);
        _changed.Remove(plant);
        _pending.Remove(plant);
        _dirty |= _managed.Remove(plant.Position);
    }

    internal void Refresh(WoodlandPlant plant)
    {
        if (_plants.TryGetValue(plant.Position, out var current) && current == plant)
            _changed.Add(plant);
    }

    internal void Refresh(HashSet<Vector3Int> points)
    {
        foreach (var at in points)
            if (_plants.TryGetValue(at, out var plant)) _changed.Add(plant);
    }

    [OnEvent]
    public void OnCuttingChanged(TreeCuttingAreaChangedEvent change) => _cuttingChanged = true;

    private TendedBy ProviderFor(WoodlandPlant plant)
    {
        if (!plant.Alive) return TendedBy.None;
        foreach (var post in _posts)
        {
            var provider = post.ProviderFor(plant);
            if (provider != TendedBy.None) return provider;
        }
        return TendedBy.None;
    }

    private void Prepare(TimberbornFireSystem system)
    {
        if (system.Simulator is not TimberbornComputeFireSimulator simulation) return;
        if (RequiredSteps == 0)
        {
            double hour = _day.DayLengthInSeconds / 24d;
            RequiredSteps = Math.Max(1, (int)Math.Ceiling(hour / TimberbornFireCadence.Default.Interval.TotalSeconds));
        }

        foreach (var post in _posts) post.Refresh(_cuttingChanged);
        _cuttingChanged = false;
        foreach (var plant in _changed) Assign(plant, ProviderFor(plant));
        _changed.Clear();
        if (!_dirty && _published == simulation) return;
        simulation.SetIgnitionResistance(_managed);
        _dirty = false;
        _published = simulation;
    }

    private void Assign(WoodlandPlant plant, TendedBy provider)
    {
        plant.Assign(provider);
        if (provider != TendedBy.None && !plant.Managed) _pending.Add(plant);
        else _pending.Remove(plant);
        _dirty |= plant.Managed ? _managed.Add(plant.Position) : _managed.Remove(plant.Position);
    }

    // Work is earned only after a committed step and applies from the next one.
    private void Complete(GpuFireStepResult step)
    {
        if (_pending.Count == 0 || !_hours.AreWorkingHours) return;
        foreach (var plant in _pending)
        {
            plant.Tend();
            if (plant.Managed) _dirty |= _managed.Add(plant.Position);
        }
        _pending.RemoveWhere(static plant => plant.Managed);
    }
}
