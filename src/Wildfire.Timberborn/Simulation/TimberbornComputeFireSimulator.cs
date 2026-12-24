using System.Diagnostics;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

public interface ITimberbornConfigurableFireSimParameters
{
    void UpdateParameters(FireSimParameters parameters);
}

public sealed partial class TimberbornComputeFireSimulator :
    IFireSimAshCollectionSimulator, IFireSimAshApplicationSimulator, IFireSimAshWashoutSimulator,
    ITimberbornGpuVisualFieldStateProvider,
    ITimberbornConfigurableFireSimParameters,
    ITimberbornFireSimPersistenceState,
    ITimberbornTransportFieldReader, ITimberbornTransportCellInspector, ITimberbornCellFieldReader,
    IFireSimAshCollectionBackend, IFireSimMaterialHandoffSimulator, IFireSimMaterialHandoffBackend,
    IDisposable
{
    public const string ApplyExternalChangesKernelName = "ApplyExternalChanges";
    public const string FullGridKernelName = "SimulateFullGrid";
    public const int ThreadGroupSizeX = 8;
    public const int ThreadGroupSizeY = 8;
    public const int ThreadGroupSizeZ = 4;

    private const int PackedCellStrideBytes = sizeof(uint);
    private const int ChangeStrideBytes = FireSimGpuProtocol.ChangeStrideBytes;
    private const int DeltaStrideBytes = FireSimGpuProtocol.DeltaStrideBytes;
    private const int VisualFieldStrideBytes = sizeof(float) * 4;
    private const int TransportFieldStrideBytes = sizeof(uint);
    private const int MaterialTargetIdStrideBytes = sizeof(uint);
    private const int MaterialFieldStrideBytes = sizeof(uint);

    private readonly ComputeShader _shader;
    private readonly ITimberbornFireLogSink _logSink;
    private ITimberbornGpuVisualFieldSurface _visualFieldSurface;
    private readonly FireSimStepCoordinator _step;
    internal FireSimStepCoordinator AirSteps => _step;
    private readonly uint _seed;
    private readonly ComputeBuffer _currentCells;
    private readonly ComputeBuffer _nextCells;
    private ComputeBuffer _externalChanges;
    private ComputeBuffer _deltas;
    private readonly ComputeBuffer _visualFields;
    private readonly ComputeBuffer _currentTransportFields;
    private readonly ComputeBuffer _nextTransportFields;
    private readonly ComputeBuffer _materialTargetIds;
    private readonly ComputeBuffer _materialFields;
    private readonly TimberbornMaterialHandoffBuffers? _materialHandoff;
    private readonly ComputeBuffer _deltaCounter;
    private FireSimParameters _parameters;
    private readonly ITimberbornWindProvider _windProvider;
    private readonly int _applyExternalChangesKernel;
    private readonly string _inputKernelName;
    private readonly int _fullGridKernel;
    private readonly string _simulationKernelName;
    private TimberbornGpuVisualFieldSurfaceBindingLifecycle? _visualFieldBindingLifecycle;
    private ComputeBuffer _readCells;
    private ComputeBuffer _writeCells;
    private ComputeBuffer _readTransportFields;
    private ComputeBuffer _writeTransportFields;
    private bool _disposed;

    public TimberbornComputeFireSimulator(
        FireGrid grid,
        ReadOnlySpan<ushort> initialCells,
        ComputeShader shader,
        ITimberbornFireLogSink logSink)
        : this(grid, initialCells, shader, logSink, NullTimberbornGpuVisualFieldSurface.Instance)
    {
    }

    public TimberbornComputeFireSimulator(
        FireGrid grid,
        ReadOnlySpan<ushort> initialCells,
        ComputeShader shader,
        ITimberbornFireLogSink logSink,
        ITimberbornGpuVisualFieldSurface visualFieldSurface)
        : this(grid, initialCells, shader, logSink, visualFieldSurface, FireSimParameters.Default)
    {
    }

    public TimberbornComputeFireSimulator(
        FireGrid grid,
        ReadOnlySpan<ushort> initialCells,
        ComputeShader shader,
        ITimberbornFireLogSink logSink,
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        FireSimParameters parameters)
        : this(
            grid,
            initialCells,
            shader,
            logSink,
            visualFieldSurface,
            parameters,
            ReadOnlySpan<WildfireMaterialField>.Empty)
    {
    }

    public TimberbornComputeFireSimulator(
        FireGrid grid,
        ReadOnlySpan<ushort> initialCells,
        ComputeShader shader,
        ITimberbornFireLogSink logSink,
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        FireSimParameters parameters,
        ReadOnlySpan<WildfireMaterialField> materialFields)
        : this(grid, initialCells, shader, logSink, visualFieldSurface, parameters, materialFields, NullTimberbornWindProvider.Instance)
    {
    }

    public TimberbornComputeFireSimulator(
        FireGrid grid,
        ReadOnlySpan<ushort> initialCells,
        ComputeShader shader,
        ITimberbornFireLogSink logSink,
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        FireSimParameters parameters,
        ReadOnlySpan<WildfireMaterialField> materialFields,
        ITimberbornWindProvider windProvider)
        : this(grid, TimberbornFireUpload.Fresh(grid, initialCells, materialFields), shader, logSink,
            visualFieldSurface, parameters, windProvider)
    {
    }

    private TimberbornComputeFireSimulator(
        FireGrid grid, TimberbornFireUpload upload, ComputeShader shader, ITimberbornFireLogSink logSink,
        ITimberbornGpuVisualFieldSurface visualFieldSurface, FireSimParameters parameters, ITimberbornWindProvider windProvider)
    {
        _shader = shader ?? throw new ArgumentNullException(nameof(shader));
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        _visualFieldSurface = visualFieldSurface ?? throw new ArgumentNullException(nameof(visualFieldSurface));
        _parameters = parameters;
        _windProvider = windProvider ?? throw new ArgumentNullException(nameof(windProvider));
        Grid = grid;
        _step = upload.Step;
        _seed = upload.Seed;
        _inputKernelName = shader.HasKernel(ChangedInputsKernel) ? ChangedInputsKernel : ApplyExternalChangesKernelName;
        _applyExternalChangesKernel = _shader.FindKernel(_inputKernelName);
        _simulationKernelName = shader.HasKernel(ChangedFieldsKernel) ? ChangedFieldsKernel : FullGridKernelName;
        _fullGridKernel = _shader.FindKernel(_simulationKernelName);

        try
        {
            _currentCells = CreateBuffer(grid.CellCount, PackedCellStrideBytes, ComputeBufferType.Structured);
            _nextCells = CreateBuffer(grid.CellCount, PackedCellStrideBytes, ComputeBufferType.Structured);
            _externalChanges = CreateBuffer(grid.CellCount, ChangeStrideBytes, ComputeBufferType.Structured);
            _deltas = CreateBuffer(FireSimGpuProtocol.GetDeltaCapacity(grid.CellCount, _externalChanges.count), DeltaStrideBytes, ComputeBufferType.Append);
            _visualFields = CreateBuffer(grid.CellCount, VisualFieldStrideBytes, ComputeBufferType.Structured);
            _currentTransportFields = CreateBuffer(grid.CellCount, TransportFieldStrideBytes, ComputeBufferType.Structured);
            _nextTransportFields = CreateBuffer(grid.CellCount, TransportFieldStrideBytes, ComputeBufferType.Structured);
            _materialTargetIds = CreateBuffer(grid.CellCount, MaterialTargetIdStrideBytes, ComputeBufferType.Structured);
            _materialFields = CreateBuffer(grid.CellCount, MaterialFieldStrideBytes, ComputeBufferType.Structured);
            _deltaCounter = CreateBuffer(1, sizeof(uint), ComputeBufferType.Raw);

            _materialHandoff = new TimberbornMaterialHandoffBuffers(upload.Slots);
            _currentCells.SetData(upload.Cells);
            _nextCells.SetData(upload.Cells);
            _currentTransportFields.SetData(upload.Transport);
            _nextTransportFields.SetData(upload.Transport);
            _materialTargetIds.SetData(upload.Targets);
            _materialFields.SetData(upload.Companions);
            if (upload.Restored)
                _visualFields.SetData(TimberbornVisualFieldProjection.Restore(upload.Cells, upload.Transport, parameters));
            _readCells = _currentCells;
            _writeCells = _nextCells;
            _readTransportFields = _currentTransportFields;
            _writeTransportFields = _nextTransportFields;
            if (_simulationKernelName == ChangedFieldsKernel) WarmKernels();
            if (TimberbornAutoDispatchPolicy.IsAllowedCellCount(grid.CellCount))
            {
                _visualFieldBindingLifecycle = new TimberbornGpuVisualFieldSurfaceBindingLifecycle(
                    _visualFieldSurface,
                    _visualFields,
                    _readTransportFields,
                    _materialFields,
                    grid,
                    VisualFieldStrideBytes);
                _visualFieldBindingLifecycle.Bind();
            }
            else
            {
                _logSink.Warning(
                    "wildfire_timberborn_gpu_visual_field_surface_disabled " +
                    "reason=map_too_large " +
                    $"cell_count={grid.CellCount} " +
                    $"limit={TimberbornAutoDispatchPolicy.CellLimit}");
            }

            _logSink.Info(
                $"wildfire_timberborn_gpu_simulator_initialized width={grid.Width} height={grid.Height} depth={grid.Depth} cell_count={grid.CellCount}");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public FireGrid Grid { get; }

    public int Width => Grid.Width;

    public int Height => Grid.Height;

    public int Depth => Grid.Depth;

    public TimberbornGpuVisualFieldSurfaceState VisualFieldSurfaceState => _visualFieldSurface.State;

    // Exposed for the GPU indirect renderer. _visualFields is constant after init.
    public ComputeBuffer VisualFieldsBuffer => _visualFields;
    internal ComputeBuffer MaterialTargetsBuffer => _materialTargetIds;

    // Exposed for the GPU indirect renderer. Swaps each tick via SwapCellBuffers().
    public ComputeBuffer CurrentTransportFieldsBuffer => _readTransportFields;

    public ComputeBuffer CurrentAtmosphericFieldsBuffer => CurrentTransportFieldsBuffer;

    public void UpdateParameters(FireSimParameters parameters)
    {
        _step.InvalidateSettledField();
        _parameters = parameters;
        _logSink.Info(
            "wildfire_timberborn_gpu_parameters_updated " +
            $"ignition={parameters.IgnitionPoint} " +
            $"water_ignition_penalty={parameters.FireWaterIgnitionPenalty} " +
            $"fuel_burn_down={parameters.FireFuelBurnDownPressureNumerator}/{parameters.FireFuelBurnDownPressureDenominator}");
    }

    public IReadOnlyList<ushort> ReadFireCells()
    {
        ThrowIfDisposed();
        return TimberbornPackedCellReadback.Read(Grid.CellCount,
            (cells, count) => _readCells.GetData(cells, 0, 0, count));
    }

    public IReadOnlyList<uint> ReadTransportFields()
    {
        ThrowIfDisposed();

        uint[] transportFields = new uint[Grid.CellCount];
        _readTransportFields.GetData(transportFields);
        return transportFields;
    }

    uint ITimberbornTransportCellInspector.InspectTransportCell(int cellIndex)
    {
        ThrowIfDisposed();
        return _step.InspectTransportCell(this, cellIndex);
    }

    public TimberbornFireSimPersistenceSnapshot CaptureFireSimState()
    {
        // Keep the legacy shape, but use the same quiescent/known-state boundary as complete saves.
        ThrowIfDisposed();
        var legacy = _step.CaptureLegacySnapshot(this);
        return new(Width, Height, Depth, legacy.Tick, legacy.Cells, legacy.TransportFields);
    }

    public void RestoreFireSimState(TimberbornFireSimPersistenceSnapshot snapshot)
    {
        _step.InvalidateSettledField();
        if (snapshot is null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        ThrowIfDisposed();
        if (snapshot.Width != Width ||
            snapshot.Height != Height ||
            snapshot.Depth != Depth ||
            snapshot.Cells.Count != Grid.CellCount)
        {
            throw new ArgumentException("FireSim persistence snapshot dimensions do not match the live simulator.", nameof(snapshot));
        }

        uint[] cells = snapshot.Cells.Select(static cell => (uint)cell).ToArray();
        uint[] transportFields = snapshot.TransportFields.Count == Grid.CellCount
            ? snapshot.TransportFields.ToArray() : new uint[Grid.CellCount];
        _step.InitializeLegacyBuffers(snapshot.Tick, () =>
        {
            _readCells.SetData(cells);
            _writeCells.SetData(cells);
            _readTransportFields.SetData(transportFields);
            _writeTransportFields.SetData(transportFields);
            _visualFields.SetData(TimberbornVisualFieldProjection.Restore(cells, transportFields, _parameters));
            _visualFieldBindingLifecycle?.UpdateTransportFieldsBuffer(_readTransportFields);
            _visualFieldBindingLifecycle?.UpdateMaterialFieldsBuffer(_materialFields);
            _visualFieldBindingLifecycle?.MarkUpdated(snapshot.Tick);
        });
        _logSink.Info(
            "wildfire_timberborn_gpu_simulator_state_restored " +
            $"tick={_step.CurrentTick} " +
            $"cell_count={Grid.CellCount} " +
            $"atmospheric_fields={snapshot.TransportFields.Count}");
    }

    internal bool QueueAshMoves(IReadOnlyList<LooseAshMove> moves)
    {
        if (!_step.CanQueueAshMoves(moves.Count)) return false;
        foreach (var move in moves)
        {
            RegisterChange(move.Lift);
            RegisterChange(move.Drop);
        }
        return true;
    }

    public void RegisterChange(FireSimChange change)
    {
        _step.RegisterChange(change);
    }

    public GpuFireStepResult Tick()
    {
        ThrowIfDisposed();
        uint dispatchTick = _step.CurrentTick + 1;
        bool stepReturned = false;
        try
        {
#if WILDFIRE_VERIFY_PROJECTION
            var rest = PredictRestForComparison();
#endif
            GpuFireStepResult result = _step.Tick(this);
            stepReturned = true;
#if WILDFIRE_VERIFY_PROJECTION
            if (rest is not null) VerifyRestAgainstShader(rest, result);
#endif
            _logSink.StepInfo(
                $"wildfire_timberborn_gpu_listeners_notified tick={result.Tick} listener_count={_step.ListenerCount} delta_count={result.Deltas.Count}");
            return result;
        }
        catch (Exception exception)
        {
            try
            {
                _logSink.Warning(
                    $"wildfire_timberborn_gpu_dispatch_failed tick={dispatchTick} message=\"{exception.Message}\"");
            }
            catch
            {
                // Diagnostics must not replace the authoritative step outcome.
            }
            if (stepReturned)
                throw new FireSimStepInputException(FireSimStepInputOutcome.Committed, exception);
            throw;
        }
    }

    public GpuFireStepResult? TryTickWithInput(FireSimChange input, Action commitInput)
    {
        ThrowIfDisposed();
        return _step.TryTickWithInput(this, input, commitInput);
    }

    public GpuFireStepResult? TryCollectAsh(FireSimAshCollectionInput input, Action<FireSimAshCollectionReceipt> commitCollection)
    {
        ThrowIfDisposed();
        return _step.TryCollectAsh(this, input, commitCollection);
    }

    public GpuFireStepResult? TryWashOutAsh(FireSimAshWashoutInput input, Action<FireSimAshWashoutReceipt> commitWashout)
    {
        ThrowIfDisposed();
        return _step.TryWashOutAsh(this, input, commitWashout);
    }

    public FireSimAshApplicationStepResult? TryApplyCleanAsh(FireSimAshApplicationInput input, Action<FireSimAshApplicationReceipt> commitApplication)
    {
        ThrowIfDisposed();
        return _step.TryApplyCleanAsh(this, input, commitApplication);
    }

    public bool IsSlotKnown(FireSimMaterialIdentity identity)
    {
        ThrowIfDisposed();
        return _step.IsSlotKnown(identity);
    }

    public bool TryGetMaterialArchive(FireSimMaterialIdentity identity, out FireSimMaterialArchive archive) =>
        _step.TryGetMaterialArchive(identity, out archive);

    public GpuFireStepResult? TryHandoffMaterial(FireSimMaterialHandoffBatch batch, Action<FireSimMaterialHandoffReceipt> commit)
    {
        ThrowIfDisposed();
#if WILDFIRE_VERIFY_PROJECTION
        var prediction = PredictRestForComparison();
        if (prediction is not null && FireSimRest.PreservesAsh(prediction.Before, batch))
        {
            if (commit is null) throw new ArgumentNullException(nameof(commit));
            FireSimMaterialHandoffReceipt? receipt = null;
            var result = _step.TryHandoffMaterial(this, batch, value => { receipt = value; commit(value); });
            if (result is { } step)
            {
                try { VerifyRestAgainstShader(prediction, step, receipt); }
                catch (Exception ex) { throw new FireSimStepInputException(FireSimStepInputOutcome.Committed, ex); }
            }
            return result;
        }
#endif
        return _step.TryHandoffMaterial(this, batch, commit);
    }

    int IFireSimMaterialHandoffBackend.MaterialHandoffCapacity => Grid.CellCount;
    void IFireSimMaterialHandoffBackend.PrepareMaterialHandoff(FireSimMaterialHandoffBatch batch, int orderedCommandCount)
    {
        _step.InvalidateSettledField();
        ReserveStepCapacity(orderedCommandCount);
        _materialHandoff!.Upload(batch);
    }
    uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffHeader() => _materialHandoff!.ReadHeader();
    uint[] IFireSimMaterialHandoffBackend.ReadMaterialHandoffReceipts(int count) => _materialHandoff!.ReadReceipts(count);

    FireSimGpuChange IFireSimAshCollectionBackend.ReadAppliedChange(int changeIndex)
    {
        var applied = new FireSimGpuChange[1];
        _externalChanges.GetData(applied, 0, changeIndex, 1);
        return applied[0];
    }

    void IFireSimStepBackend.ResetDeltaCounter(uint dispatchTick)
    {
        _step.InvalidateSettledField();
        _logSink.StepInfo(
            $"wildfire_timberborn_gpu_queued_changes tick={dispatchTick} queued_changes={_step.PendingChangeCount} upload_capacity={_externalChanges.count} valid_changes={_step.LastUploadedChangeCount} ignored_changes={_step.LastIgnoredChangeCount}");
        _deltas.SetCounterValue(0);
    }

    void IFireSimStepBackend.ApplyExternalChanges(uint dispatchTick, FireSimChange[] changes)
    {
        _step.InvalidateSettledField();
        _externalChanges.SetData(FireSimGpuProtocol.EncodeChanges(changes), 0, 0, changes.Length);
        BindKernel(_applyExternalChangesKernel, dispatchTick, checked((uint)changes.Length));
        DispatchKernel(_applyExternalChangesKernel, _inputKernelName, dispatchTick, changes.Length, 1, 1, 1);
    }

    void IFireSimStepBackend.Simulate(uint dispatchTick)
    {
        _step.InvalidateSettledField();
        BindKernel(_fullGridKernel, dispatchTick, 0u);
        int groupsX = GetThreadGroups(Width, ThreadGroupSizeX);
        int groupsY = GetThreadGroups(Height, ThreadGroupSizeY);
        int groupsZ = GetThreadGroups(Depth, ThreadGroupSizeZ);
        DispatchKernel(_fullGridKernel, _simulationKernelName, dispatchTick, 0, groupsX, groupsY, groupsZ);
    }

    void IFireSimStepBackend.SwapBuffers(uint dispatchTick)
    {
        _step.InvalidateSettledField();
        SwapCellBuffers();
        _visualFieldBindingLifecycle?.UpdateTransportFieldsBuffer(_readTransportFields);
        _visualFieldBindingLifecycle?.UpdateMaterialFieldsBuffer(_materialFields);
        _visualFieldBindingLifecycle?.MarkUpdated(dispatchTick);
    }

    public IDisposable Subscribe(IFireSimListener listener)
    {
        return _step.Subscribe(listener);
    }

    public void Dispose()
    {
        _step.InvalidateSettledField();
        if (_disposed)
        {
            return;
        }

        _visualFieldBindingLifecycle?.Unbind();
        _cellWords = null;
#if WILDFIRE_VERIFY_PROJECTION
        _auditReadback = null;
#endif
        _materialHandoff?.Dispose();
        new[]
        {
            _currentCells,
            _nextCells,
            _externalChanges,
            _deltas,
            _visualFields,
            _currentTransportFields,
            _nextTransportFields,
            _materialTargetIds,
            _materialFields,
            _deltaCounter,
        }
            .Where(static buffer => buffer != null)
            .ToList()
            .ForEach(static buffer => buffer.Release());
        _logSink.Info(
            $"wildfire_timberborn_gpu_simulator_disposed tick={_step.CurrentTick} queued_changes={_step.PendingChangeCount} listener_count={_step.ListenerCount}");
        _disposed = true;
    }

    private void DispatchKernel(int kernel, string kernelName, uint tick, int changeCount, int groupsX, int groupsY, int groupsZ)
    {
        long started = StepClock.Now;
        _logSink.StepInfo(
            $"wildfire_timberborn_gpu_dispatch_kernel_started kernel={kernelName} tick={tick} groups={groupsX}x{groupsY}x{groupsZ} change_count={changeCount}");
        _shader.Dispatch(kernel, groupsX, groupsY, groupsZ);
        long completed = StepClock.Now;
        _logSink.StepInfo(
            $"wildfire_timberborn_gpu_dispatch_kernel_completed kernel={kernelName} tick={tick} " +
            $"elapsed_ms={StepClock.FormatMs(started, completed)}");
    }

    // A newly installed Metal shader can spend hundreds of milliseconds
    // creating its first pipeline. Submit one empty group during world setup.
    // Every real dispatch binds the full cell count again. No tick or swap.
    private void WarmKernels()
    {
#if WILDFIRE_STAGE_TRACE
        var timer = Stopwatch.StartNew();
#endif
        _deltas.SetCounterValue(0);
        BindKernel(_applyExternalChangesKernel, _step.CurrentTick, 0);
        _shader.Dispatch(_applyExternalChangesKernel, 1, 1, 1);
        BindKernel(_fullGridKernel, _step.CurrentTick, 0);
        _shader.SetInt("CellCount", 0);
        _shader.Dispatch(_fullGridKernel, 1, 1, 1);
#if WILDFIRE_STAGE_TRACE
        // Only a private timing build waits for compilation here.
        uint[] count = new uint[1];
        ComputeBuffer.CopyCount(_deltas, _deltaCounter, 0);
        _deltaCounter.GetData(count);
        if (count[0] != 0) throw new InvalidOperationException("Empty dispatch emitted changes.");
        _logSink.Info($"wildfire_kernel_warmup tick={_step.CurrentTick} elapsed_ms={timer.Elapsed.TotalMilliseconds:F3}");
#endif
    }

    private void BindKernel(int kernel, uint tick, uint changeCount)
    {
        _shader.SetInt("Width", Width);
        _shader.SetInt("Height", Height);
        _shader.SetInt("Depth", Depth);
        _shader.SetInt("CellCount", Grid.CellCount);
        _shader.SetInt("Tick", unchecked((int)tick));
        _shader.SetInt("Seed", unchecked((int)_seed));
        _shader.SetInt("ChangeCount", unchecked((int)changeCount));
        FireSimWind wind = _windProvider.CurrentWind.Normalized();
        _shader.SetFloat("WindDirectionX", wind.DirectionX);
        _shader.SetFloat("WindDirectionY", wind.DirectionY);
        _shader.SetFloat("WindStrength", wind.Strength);
        BindParameters();
        _shader.SetBuffer(kernel, "CurrentCells", _readCells);
        _shader.SetBuffer(kernel, "NextCells", _writeCells);
        _shader.SetBuffer(kernel, "ExternalChanges", _externalChanges);
        _shader.SetBuffer(kernel, "Deltas", _deltas);
        _shader.SetBuffer(kernel, "VisualFields", _visualFields);
        _shader.SetBuffer(kernel, "CurrentAtmosphericFields", _readTransportFields);
        _shader.SetBuffer(kernel, "NextAtmosphericFields", _writeTransportFields);
        _shader.SetBuffer(kernel, "CompanionFields", _materialFields);
        _shader.SetBuffer(kernel, "MaterialTargetIds", _materialTargetIds);
        _materialHandoff!.Bind(_shader, kernel);
    }

    private void BindParameters()
    {
        _shader.SetFloat("VisualFireBaseIntensity", _parameters.VisualFireBaseIntensity);
        _shader.SetFloat("VisualFireHeatWeight", _parameters.VisualFireHeatWeight);
        _shader.SetFloat("VisualSmokeBaseIntensity", _parameters.VisualSmokeBaseIntensity);
        _shader.SetFloat("VisualSmokeFuelWeight", _parameters.VisualSmokeFuelWeight);
        _shader.SetFloat("VisualSmokeHeatWeight", _parameters.VisualSmokeHeatWeight);
        _shader.SetFloat("VisualAshBaseIntensity", _parameters.AshPresentationBaseIntensity);
        _shader.SetFloat("VisualAshFuelWeight", _parameters.AshPresentationFuelWeight);
        _shader.SetFloat("VisualAshHeatWeight", _parameters.AshPresentationHeatWeight);
        _shader.SetFloat("VisualVisibilityHeatWeight", _parameters.VisualVisibilityHeatWeight);
        _shader.SetFloat("VisualVisibilitySmokeWeight", _parameters.VisualVisibilitySmokeWeight);
        _shader.SetFloat("VisualVisibilityAshWeight", _parameters.AshPresentationVisibilityWeight);
        _shader.SetInt("FireIgnitionBaseHeat", unchecked((int)_parameters.IgnitionPoint));
        _shader.SetInt("FireWaterIgnitionPenalty", unchecked((int)_parameters.FireWaterIgnitionPenalty));
        _shader.SetInt("FireWaterFuelLock", 2);
        _shader.SetInt("FireWaterEvaporationHeat", 2);
        _shader.SetInt("FireFlammabilityBurnPressure", 2);
        _shader.SetInt("FireWaterBurnPressurePenalty", 0);
        _shader.SetInt("FireBurnHeatBase", unchecked((int)_parameters.FireBurnHeatBase));
        _shader.SetInt("FireFuelHeatWeight", unchecked((int)_parameters.FireFuelHeatWeight));
        _shader.SetInt("FireCoolingBase", 0);
        _shader.SetInt("FireFuelBurnDownPressureNumerator", unchecked((int)_parameters.FireFuelBurnDownPressureNumerator));
        _shader.SetInt("FireFuelBurnDownPressureDenominator", unchecked((int)_parameters.FireFuelBurnDownPressureDenominator));
        _shader.SetInt("FireFuelBurnDownRollSeed", unchecked((int)_parameters.FireFuelBurnDownRollSeed));
    }

    private void SwapCellBuffers()
    {
        (_readCells, _writeCells) = (_writeCells, _readCells);
        (_readTransportFields, _writeTransportFields) = (_writeTransportFields, _readTransportFields);
    }

    private static int GetThreadGroups(int dimension, int threadGroupSize)
    {
        return (dimension + threadGroupSize - 1) / threadGroupSize;
    }

    private static ComputeBuffer CreateBuffer(int count, int strideBytes, ComputeBufferType type)
    {
        return new ComputeBuffer(count, strideBytes, type);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(TimberbornComputeFireSimulator));
        }
    }
}
