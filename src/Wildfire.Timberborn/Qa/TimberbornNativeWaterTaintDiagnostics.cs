#if WILDFIRE_DEVELOPMENT_QA
using Bindito.Core;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Qa;

/// <summary>Explicit native-water and paired ash-removal experiments on disposable saves.</summary>
public sealed class TimberbornNativeWaterTaintDiagnostics
{
    internal static readonly string[] Commands = { "qa-native-water-cell", "qa-native-water-taint", "qa-native-ash-washout", "qa-native-soil-cell" };
    private readonly TimberbornFireRuntime _runtime;
    private readonly MapSize _map;
    private readonly ITickableSingletonService _ticks;
    private readonly Func<TimberbornNativeWaterTaint> _create;
    private readonly NativeResourceCoordinator _guard;
    private TimberbornNativeWaterTaint? _water;
    private readonly TimberbornNativeAshSoil _soil;

    public TimberbornNativeWaterTaintDiagnostics(TimberbornFireRuntime runtime, MapSize map, MapIndexService indices,
        IThreadSafeWaterMap water, ITickableSingletonService ticks, NativeResourceCoordinator guard, TimberbornNativeAshSoil soil)
    {
        _runtime = runtime; _map = map; _ticks = ticks;
        _guard = guard;
        _soil = soil;
        _create = () => new(water, indices, ticks, guard);
    }

    internal TimberbornQaCommandResult Execute(string text)
    {
        if (_runtime.InitializationState != TimberbornRuntimeInitializationState.Ready || _ticks.IsStartingParallelTick)
            throw new InvalidOperationException("Native water probe requires a ready, settled game.");
        if (!_ticks.ParalleTicklIsFinished) _ticks.ForceFinishParallelTick();
        var args = text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (args.Length != 2 || !Commands.Contains(args[0], StringComparer.Ordinal) || !int.TryParse(args[1], out int index))
            throw new ArgumentException("Native water probe requires one cell index.");
        var grid = TimberbornNativeWorldDomain.Read(_map).WorldGrid;
        if (index < 0 || index >= grid.CellCount) throw new ArgumentOutOfRangeException(nameof(index));
        var (x, y, z) = grid.FromIndex(index);
        var coordinates = new Vector3Int(x, y, z);
        if (args[0] == "qa-native-soil-cell")
            return TimberbornQaCommandResult.CreateSuccess(args[0], TimberbornQaCommandState.Placeholder, Commands, _soil.Describe(coordinates));
        var water = _water ??= _create();
        string result;
        if (args[0] == "qa-native-ash-washout")
        {
            var commitWater = _guard.CaptureAtRest(() => water.PrepareUnitsDuringScope(coordinates, .02f, 3));
            FireSimAshWashoutReceipt receipt = default;
            float converted = 0;
            GpuFireStepResult? step = null;
            _runtime.DispatchResourceStep(() =>
            {
                step = _guard.TryWashOutAsh(new(index, 3), actual =>
                {
                    converted = commitWater(actual.Contamination == 0 ? (byte)0 : actual.Removed);
                    receipt = actual;
                });
                return step ?? _guard.Tick();
            });
            result = step is null ? "native_ash_washout=deferred" :
                $"native_ash_washout=committed cell={index} tick={step.Value.Tick} removed={receipt.Removed} contamination={receipt.Contamination} " +
                FormattableString.Invariant($"water_volume_converted={converted:R}");
        }
        else if (args[0] == "qa-native-water-taint")
        {
            var receipt = water.Apply(coordinates, .02f);
            result = $"native_water=tainted cell={index} x={x} y={y} z={z} " +
                FormattableString.Invariant($"depth={receipt.After.Depth:R} overflow={receipt.After.Overflow:R} before={receipt.Before.Contamination:R} after={receipt.After.Contamination:R} dose=0.02 ash_consumed=0");
        }
        else
        {
            var state = water.Read(coordinates);
            result = $"native_water=read cell={index} x={x} y={y} z={z} " +
                FormattableString.Invariant($"floor={state.Floor} ceiling={state.Ceiling} depth={state.Depth:R} overflow={state.Overflow:R} contamination={state.Contamination:R} ") +
                _guard.DescribeAshWashout();
        }
        return TimberbornQaCommandResult.CreateSuccess(args[0], TimberbornQaCommandState.Placeholder, Commands, result);
    }
}

[Context("Game")]
public sealed class TimberbornNativeWaterTaintDiagnosticsConfigurator : Configurator
{
    protected override void Configure() => Bind<TimberbornNativeWaterTaintDiagnostics>().AsSingleton();
}
#endif
