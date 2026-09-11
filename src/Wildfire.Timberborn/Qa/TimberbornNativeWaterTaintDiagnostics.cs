#if WILDFIRE_DEVELOPMENT_QA
using Bindito.Core;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Qa;

/// <summary>Explicit native-water experiment on disposable saves; never called by ash washout.</summary>
public sealed class TimberbornNativeWaterTaintDiagnostics
{
    internal static readonly string[] Commands = { "qa-native-water-cell", "qa-native-water-taint" };
    private readonly TimberbornFireRuntime _runtime;
    private readonly MapSize _map;
    private readonly ITickableSingletonService _ticks;
    private readonly Func<TimberbornNativeWaterTaint> _create;
    private TimberbornNativeWaterTaint? _water;

    public TimberbornNativeWaterTaintDiagnostics(TimberbornFireRuntime runtime, MapSize map, MapIndexService indices,
        IThreadSafeWaterMap water, ITickableSingletonService ticks, NativeResourceCoordinator guard)
    {
        _runtime = runtime; _map = map; _ticks = ticks;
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
        var water = _water ??= _create();
        string result;
        if (args[0] == "qa-native-water-taint")
        {
            var receipt = water.Apply(coordinates, .02f);
            result = $"native_water=tainted cell={index} x={x} y={y} z={z} " +
                FormattableString.Invariant($"depth={receipt.After.Depth:R} overflow={receipt.After.Overflow:R} before={receipt.Before.Contamination:R} after={receipt.After.Contamination:R} dose=0.02 ash_consumed=0");
        }
        else
        {
            var state = water.Read(coordinates);
            result = $"native_water=read cell={index} x={x} y={y} z={z} " +
                FormattableString.Invariant($"floor={state.Floor} ceiling={state.Ceiling} depth={state.Depth:R} overflow={state.Overflow:R} contamination={state.Contamination:R}");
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
