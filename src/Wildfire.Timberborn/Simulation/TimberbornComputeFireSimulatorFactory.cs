using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

public sealed class TimberbornComputeFireSimulatorFactory : ITimberbornFireSimulatorFactory, IDisposable
{
    private readonly ITimberbornFireLogSink _logSink;
    private readonly TimberbornComputeShaderLoader _shaderLoader;
    private readonly ITimberbornGpuVisualFieldSurface _visualFieldSurface;
    private readonly TimberbornFireSimParameterPresetState _fireSimParameterPresetState;
    private readonly ITimberbornWindProvider _windProvider;

    public TimberbornComputeFireSimulatorFactory(
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        TimberbornFireSimParameterPresetState fireSimParameterPresetState,
        ITimberbornWindProvider windProvider)
    {
        _logSink = new UnityTimberbornFireLogSink();
        _shaderLoader = new TimberbornComputeShaderLoader(_logSink);
        _visualFieldSurface = visualFieldSurface ?? throw new ArgumentNullException(nameof(visualFieldSurface));
        _fireSimParameterPresetState = fireSimParameterPresetState ??
            throw new ArgumentNullException(nameof(fireSimParameterPresetState));
        _windProvider = windProvider ?? throw new ArgumentNullException(nameof(windProvider));
    }

    public ITimberbornGpuVisualFieldSurface VisualFieldSurface => _visualFieldSurface;

    public TimberbornFireSimParameterPreset CurrentPreset => _fireSimParameterPresetState.CurrentPreset;

    internal TimberbornComputeFireSimulator PrepareOwned(FireSimSnapshot snapshot)
    {
        if (!SystemInfo.supportsComputeShaders)
            throw new InvalidOperationException("The current Timberborn graphics device does not support compute shaders.");
        return TimberbornComputeFireSimulator.CreateFromSnapshot(snapshot, _shaderLoader.Load(), _logSink, _windProvider);
    }

    internal void PublishOwned(TimberbornComputeFireSimulator simulator) => simulator.PublishVisualSurface(_visualFieldSurface);

    public IGpuFireSimulator Create(
        FireGrid grid,
        ReadOnlySpan<ushort> initialCells,
        ReadOnlySpan<WildfireMaterialField> materialFields)
    {
        if (!SystemInfo.supportsComputeShaders)
        {
            throw new InvalidOperationException("The current Timberborn graphics device does not support compute shaders.");
        }

        _logSink.Info("wildfire_timberborn_gpu_factory_created backend=unity_compute");
        ComputeShader shader = _shaderLoader.Load();
        TimberbornFireSimParameterPreset preset = _fireSimParameterPresetState.CurrentPreset;
        _logSink.Info(
            "wildfire_timberborn_gpu_factory_preset " +
            $"preset={TimberbornLog.FormatToken(preset.Name)} " +
            $"ignition={preset.Parameters.IgnitionPoint} " +
            $"water_ignition_penalty={preset.Parameters.FireWaterIgnitionPenalty}");
        TimberbornComputeFireSimulator simulator = new(
            grid,
            initialCells,
            shader,
            _logSink,
            _visualFieldSurface,
            preset.Parameters,
            materialFields,
            _windProvider);
        _logSink.Info(
            $"wildfire_timberborn_gpu_simulator_created width={grid.Width} height={grid.Height} depth={grid.Depth} cell_count={grid.CellCount}");

        return simulator;
    }

    public void Dispose()
    {
        _shaderLoader.Dispose();
    }
}
