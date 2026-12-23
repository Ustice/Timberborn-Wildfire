using Timberborn.HazardousWeatherSystem;
using Timberborn.MapIndexSystem;
using Timberborn.SingletonSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.WeatherSystem;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Timberborn.Ignition;

/// <summary>Translate bounded native owner/weather observations into Core-selected heat inputs.</summary>
public sealed class TimberbornNaturalIgnition : ILoadableSingleton, IUnloadableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly NaturalIgnitionRegistry _registry;
    private readonly ISoilMoistureService _moisture;
    private readonly MapIndexService _indices;
    private readonly IThreadSafeColumnTerrainMap _columns;
    private readonly WeatherService _weather;
    private readonly HazardousWeatherService _hazard;
    private readonly TimberbornFireSimParameterPresetState _presets;
    private readonly ITimberbornFireLogSink _log = new UnityTimberbornFireLogSink();
    private Pending? _pending;

    public TimberbornNaturalIgnition(TimberbornFireRuntime runtime, NaturalIgnitionRegistry registry,
        ISoilMoistureService moisture, MapIndexService indices, IThreadSafeColumnTerrainMap columns, WeatherService weather,
        HazardousWeatherService hazard, TimberbornFireSimParameterPresetState presets)
    { _runtime = runtime; _registry = registry; _moisture = moisture; _indices = indices; _columns = columns;
        _weather = weather; _hazard = hazard; _presets = presets; }

    public void Load()
    {
        _runtime.PreparingFireTick += Prepare;
        _runtime.CompletedFireTick += Complete;
    }

    public void Unload()
    {
        _runtime.PreparingFireTick -= Prepare;
        _runtime.CompletedFireTick -= Complete;
        _pending = null;
    }

    // The cycle can report an upcoming hazard. Only an active stage with the native drought ID counts.
    internal bool IsActiveDrought =>
        _weather.IsHazardousWeather && _hazard.CurrentCycleHazardousWeather?.Id == "DroughtWeather";

    private void Prepare(TimberbornFireSystem system)
    {
        uint tick = checked((system.LastTick ?? 0) + 1);
        var parameters = _presets.CurrentPreset.NaturalIgnition;
        uint hazardTick = NativeFireClock.HazardTick(tick, parameters.IntervalTicks);
        if (!parameters.IsDue(hazardTick)) return;
        // Never compete with queued suppression, occupancy changes or QA stimuli.
        // The opportunity expires rather than overwriting or delaying those inputs.
        if (system.RegisteredChangeCountSinceLastDispatch > 0 ||
            system.Simulator is not IFireSimSnapshotBackend backend || !_runtime.TryObserveFireField(out var field))
        {
            _log.Info($"wildfire_natural_ignition_skipped tick={tick} reason=pending_input_or_unavailable_field");
            return;
        }
        var grid = new FireGrid(field.Width, field.Height, field.Depth);
        var candidates = new List<NaturalIgnitionCandidate>();
        var owners = new Dictionary<int, NaturalIgnitionSource>();
        int sampled = 0, sampledWorkshops = 0, noMaterial = 0;
        foreach (var source in _registry.Observe(hazardTick / parameters.IntervalTicks))
        {
            if (!source || !source.Block || !source.Block.Positioned) continue;
            sampled++;
            if (source.Kind == NaturalIgnitionKind.FireUsingBuilding) sampledWorkshops++;
            if (Observe(source, field, grid) is not { } candidate) { noMaterial++; continue; }
            candidates.Add(candidate);
            owners.TryAdd(candidate.CellIndex, source);
        }
        bool drought = IsActiveDrought;
        var decision = NaturalIgnition.Evaluate(candidates.ToArray(), hazardTick, backend.SnapshotSeed, drought, parameters);
        _log.Info($"wildfire_natural_ignition_opportunity tick={tick} seed={backend.SnapshotSeed} " +
            $"registered={_registry.Count} sampled={sampled} no_material={noMaterial} observed={candidates.Count} buildings={decision.Buildings} dead_vegetation={decision.Vegetation} " +
            $"registered_workshops={_registry.WorkshopCount} sampled_workshops={sampledWorkshops} " +
            $"inactive={decision.Inactive} wet={decision.Wet} spent_or_hot={decision.SpentOrHot} " +
            $"drought={drought.ToString().ToLowerInvariant()} drought_multiplier={(drought ? 4 : 1)} " +
            $"interval={parameters.IntervalTicks} roll={decision.Roll} chance={decision.Chance}/64 selected={decision.CellIndex?.ToString() ?? "none"}");
        if (decision.CellIndex is not { } selected) return;
        system.RegisterChange(new FireSimChange(selected, Ignite: true), "natural_ignition");
        var origin = owners[selected];
        _pending = new(tick, selected, decision.Kind, origin.TemplateName);
        _runtime.ExpectNaturalIgnition(tick, selected, origin);
    }

    internal IEnumerable<NaturalIgnitionSource> Review(NaturalIgnitionKind kind, Guid after) =>
        _registry.Review(kind, after);

    // A hot crown takes priority over a prevention hint in the selected panel.
    internal bool IsVisibleRisk(NaturalIgnitionSource source) =>
        _runtime.FireResponseEnabled && ReadSelectedSource(source) is { Condition: SparkCondition.Eligible } candidate &&
        _runtime.ReadSelectedFireCondition(source.Id, source.Block).SparkKey(candidate) is not null;

    internal NaturalIgnitionCandidate? ReadSelectedSource(NaturalIgnitionSource source)
    {
        if (!source || source.Id == Guid.Empty || !source.Block || !source.Block.Positioned ||
            !source.Block.IsFinished || !_runtime.TryObserveFireField(out var field)) return null;
        return Observe(source, field, new(field.Width, field.Height, field.Depth));
    }

    private NaturalIgnitionCandidate? Observe(NaturalIgnitionSource source, FireFieldObservation field, FireGrid grid)
    {
        var root = source.Block.Coordinates;
        if (!TimberbornEntityComponentCells.IsInsideGrid(root, grid)) return null;
        var footprint = _runtime.ReadIgnitionFootprint(source.Id, source.Block, grid);
        if (ReadFuel(footprint, grid, field.Cells, source.Kind) is not { } fuel) return null;
        return new(fuel.Cell, source.Kind, field.Cells[fuel.Cell], fuel.Moisture, source.Active);
    }

    // The placement anchor can be several tiles from the first fueled cell
    // after rotation or partial burnout. Sample water and soil at the same spot.
    internal (int Cell, float Moisture)? ReadFuel(IgnitionFootprint footprint, FireGrid grid,
        IReadOnlyList<ushort> field, NaturalIgnitionKind kind)
    {
        if (footprint.FirstFueledBase(grid, field) is not { } first) return null;
        var (x, y, z) = grid.FromIndex(first);
        int horizontal = _indices.CellToIndex(new Vector2Int(x, y));
        if (_columns.TryGetIndexAtCeiling(horizontal, z, out int column))
            return (first, _moisture.SoilMoisture(column));
        // A raised workshop can operate without soil, but an unmapped
        // plant root cannot prove it is dry.
        return (first, kind == NaturalIgnitionKind.FireUsingBuilding ? 0f : float.NaN);
    }

    private void Complete(GpuFireStepResult step)
    {
        if (_pending is not { } pending || step.Tick != pending.Tick) return;
        _pending = null;
        bool started = step.Deltas.Any(delta => delta.CellIndex == pending.Cell &&
            PackedCell.BurningLevel(delta.OldCell) == 0 && PackedCell.BurningLevel(delta.NewCell) > 0);
        _log.Info($"wildfire_natural_ignition_result tick={step.Tick} cell={pending.Cell} kind={pending.Kind} " +
            $"template={pending.Template} started={started.ToString().ToLowerInvariant()}");
    }

    private sealed record Pending(uint Tick, int Cell, NaturalIgnitionKind Kind, string Template);
}
