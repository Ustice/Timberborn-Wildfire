using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Visuals;

public interface ITimberbornGpuVisualFieldSurface
{
    TimberbornGpuVisualFieldSurfaceState State { get; }

    bool TryGetBinding(out TimberbornGpuVisualFieldSurfaceBinding binding);

    void Bind(TimberbornGpuVisualFieldSurfaceBinding binding);

    void MarkUpdated(uint tick);

    IReadOnlyList<TimberbornGpuVisualFieldSample> InspectCells(IReadOnlyList<int> cellIndices);

    TimberbornSmokeHeightTelemetry SnapshotSmokeHeight();

    void Unbind();
}

public interface ITimberbornGpuVisualFieldStateProvider
{
    TimberbornGpuVisualFieldSurfaceState VisualFieldSurfaceState { get; }
}

public static class TimberbornGpuVisualFieldChannels
{
    public const string Fire = "fire";
    public const string Smoke = "smoke";
    public const string Ash = "ash";
    public const string Visibility = "visibility";

    public static readonly IReadOnlyList<string> All = new[]
    {
        Fire,
        Smoke,
        Ash,
        Visibility,
    };
}

public sealed record TimberbornGpuVisualFieldSurfaceBinding
{
    public TimberbornGpuVisualFieldSurfaceBinding(
        object visualFieldsBuffer,
        int width,
        int height,
        int depth,
        int cellCount,
        int strideBytes,
        IReadOnlyList<string> channels)
        : this(
            visualFieldsBuffer,
            transportFieldsBuffer: null,
            width,
            height,
            depth,
            cellCount,
            strideBytes,
            channels)
    {
    }

    public TimberbornGpuVisualFieldSurfaceBinding(
        object visualFieldsBuffer,
        object? transportFieldsBuffer,
        int width,
        int height,
        int depth,
        int cellCount,
        int strideBytes,
        IReadOnlyList<string> channels)
        : this(
            visualFieldsBuffer,
            transportFieldsBuffer,
            materialFieldsBuffer: null,
            width,
            height,
            depth,
            cellCount,
            strideBytes,
            channels)
    {
    }

    public TimberbornGpuVisualFieldSurfaceBinding(
        object visualFieldsBuffer,
        object? transportFieldsBuffer,
        object? materialFieldsBuffer,
        int width,
        int height,
        int depth,
        int cellCount,
        int strideBytes,
        IReadOnlyList<string> channels)
    {
        if (visualFieldsBuffer is null)
        {
            throw new ArgumentNullException(nameof(visualFieldsBuffer));
        }

        RequirePositive(width, nameof(width));
        RequirePositive(height, nameof(height));
        RequirePositive(depth, nameof(depth));
        RequirePositive(cellCount, nameof(cellCount));
        RequirePositive(strideBytes, nameof(strideBytes));

        if (channels is null)
        {
            throw new ArgumentNullException(nameof(channels));
        }

        if (channels.Count != 4 ||
            !channels.SequenceEqual(TimberbornGpuVisualFieldChannels.All, StringComparer.Ordinal))
        {
            throw new ArgumentException(
                "Visual field channels must be fire, smoke, ash, and visibility in buffer order.",
                nameof(channels));
        }

        VisualFieldsBuffer = visualFieldsBuffer;
        TransportFieldsBuffer = transportFieldsBuffer;
        MaterialFieldsBuffer = materialFieldsBuffer;
        Width = width;
        Height = height;
        Depth = depth;
        CellCount = cellCount;
        StrideBytes = strideBytes;
        Channels = channels;
    }

    public object VisualFieldsBuffer { get; }

    public object? TransportFieldsBuffer { get; }

    public object? MaterialFieldsBuffer { get; }

    public object? AtmosphericFieldsBuffer => TransportFieldsBuffer;

    public object? CompanionFieldsBuffer => MaterialFieldsBuffer;

    public int Width { get; }

    public int Height { get; }

    public int Depth { get; }

    public int CellCount { get; }

    public int StrideBytes { get; }

    public IReadOnlyList<string> Channels { get; }

    public bool TryGetComputeBuffer(out ComputeBuffer computeBuffer)
    {
        if (VisualFieldsBuffer is ComputeBuffer buffer)
        {
            computeBuffer = buffer;
            return true;
        }

        computeBuffer = null!;
        return false;
    }

    public TimberbornGpuVisualFieldSurfaceBinding WithTransportFieldsBuffer(object? transportFieldsBuffer)
    {
        return new TimberbornGpuVisualFieldSurfaceBinding(
            VisualFieldsBuffer,
            transportFieldsBuffer,
            MaterialFieldsBuffer,
            Width,
            Height,
            Depth,
            CellCount,
            StrideBytes,
            Channels);
    }

    public TimberbornGpuVisualFieldSurfaceBinding WithMaterialFieldsBuffer(object? materialFieldsBuffer)
    {
        return new TimberbornGpuVisualFieldSurfaceBinding(
            VisualFieldsBuffer,
            TransportFieldsBuffer,
            materialFieldsBuffer,
            Width,
            Height,
            Depth,
            CellCount,
            StrideBytes,
            Channels);
    }

    private static void RequirePositive(int value, string name)
    {
        if (value <= 0)
        {
            throw new ArgumentOutOfRangeException(name, value, "Visual field binding values must be positive.");
        }
    }
}

public sealed record TimberbornGpuVisualFieldSample(
    int CellIndex,
    uint? Tick,
    float Fire,
    float Smoke,
    float Ash,
    float Visibility,
    float Steam = 0f,
    float AtmosphericSmoke = 0f,
    float SmokeContamination = 0f,
    float AshContamination = 0f,
    bool Source = false);

public sealed record TimberbornGpuVisualFieldSurfaceState(
    bool IsBound,
    int? Width = null,
    int? Height = null,
    int? Depth = null,
    int? CellCount = null,
    int? StrideBytes = null,
    IReadOnlyList<string>? Channels = null,
    uint? LastUpdatedTick = null,
    TimberbornSmokeHeightTelemetry? SmokeHeightTelemetry = null)
{
    public static readonly TimberbornGpuVisualFieldSurfaceState Unbound = new(IsBound: false);
}

public sealed record TimberbornSmokeHeightTelemetry(
    uint? Tick,
    int SmokeCellCount,
    int GroundContactSmokeCellCount,
    int AbsoluteGroundSmokeCellCount,
    int NearBottomSmokeCellCount,
    int LowestSmokeZ,
    int HighestSmokeZ,
    int PeakSmoke,
    int SmokeCellCountAtLowestZ,
    int ContaminatedSmokeCellCount,
    int SourceSmokeCellCount = 0,
    int NonSourceSmokeCellCount = 0,
    int NonSourceGroundContactSmokeCellCount = 0,
    int MaxNonSourceSmokeDistanceFromSource = -1)
{
    public static readonly TimberbornSmokeHeightTelemetry Empty = new(
        Tick: null,
        SmokeCellCount: 0,
        GroundContactSmokeCellCount: 0,
        AbsoluteGroundSmokeCellCount: 0,
        NearBottomSmokeCellCount: 0,
        LowestSmokeZ: -1,
        HighestSmokeZ: -1,
        PeakSmoke: 0,
        SmokeCellCountAtLowestZ: 0,
        ContaminatedSmokeCellCount: 0,
        SourceSmokeCellCount: 0,
        NonSourceSmokeCellCount: 0,
        NonSourceGroundContactSmokeCellCount: 0,
        MaxNonSourceSmokeDistanceFromSource: -1);
}

public class TimberbornGpuVisualFieldSurface : ITimberbornGpuVisualFieldSurface
{
    public const int MaxInspectionCellCount = 256;

    private readonly ITimberbornFireLogSink _logSink;
    private readonly ITimberbornGpuVisualFieldDataReader _dataReader;
    private TimberbornGpuVisualFieldSurfaceBinding? _binding;

    public TimberbornGpuVisualFieldSurface(ITimberbornFireLogSink logSink)
        : this(logSink, NullTimberbornGpuVisualFieldDataReader.Instance)
    {
    }

    public TimberbornGpuVisualFieldSurface(
        ITimberbornFireLogSink logSink,
        ITimberbornGpuVisualFieldDataReader dataReader)
    {
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        _dataReader = dataReader ?? throw new ArgumentNullException(nameof(dataReader));
        State = TimberbornGpuVisualFieldSurfaceState.Unbound;
    }

    public TimberbornGpuVisualFieldSurfaceState State { get; private set; }

    public bool TryGetBinding(out TimberbornGpuVisualFieldSurfaceBinding binding)
    {
        if (_binding is null)
        {
            binding = null!;
            return false;
        }

        binding = _binding;
        return true;
    }

    public void Bind(TimberbornGpuVisualFieldSurfaceBinding binding)
    {
        _binding = binding ?? throw new ArgumentNullException(nameof(binding));
        State = new TimberbornGpuVisualFieldSurfaceState(
            IsBound: true,
            Width: binding.Width,
            Height: binding.Height,
            Depth: binding.Depth,
            CellCount: binding.CellCount,
            StrideBytes: binding.StrideBytes,
            Channels: binding.Channels,
            LastUpdatedTick: null,
            SmokeHeightTelemetry: null);
        _logSink.StepInfo(
            "wildfire_timberborn_gpu_visual_field_surface_bound " +
            $"width={binding.Width} " +
            $"height={binding.Height} " +
            $"depth={binding.Depth} " +
            $"cell_count={binding.CellCount} " +
            $"stride_bytes={binding.StrideBytes} " +
            $"channels={string.Join(",", binding.Channels)}");
    }

    public void MarkUpdated(uint tick)
    {
        if (_binding is null)
        {
            return;
        }

        State = State with
        {
            LastUpdatedTick = tick,
            SmokeHeightTelemetry = null,
        };
        _logSink.StepInfo(
            "wildfire_timberborn_gpu_visual_field_surface_updated " +
            $"tick={tick} " +
            $"cell_count={_binding.CellCount} " +
            $"channels={string.Join(",", _binding.Channels)}");
    }

    public IReadOnlyList<TimberbornGpuVisualFieldSample> InspectCells(IReadOnlyList<int> cellIndices)
    {
        if (cellIndices is null)
        {
            throw new ArgumentNullException(nameof(cellIndices));
        }

        if (_binding is null)
        {
            throw new InvalidOperationException("Visual field surface must be bound before inspecting cells.");
        }

        if (cellIndices.Count > MaxInspectionCellCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cellIndices),
                cellIndices.Count,
                $"Visual field inspection is limited to {MaxInspectionCellCount} cells per request.");
        }

        int[] requestedCellIndices = cellIndices.ToArray();
        int[] invalidCellIndices = requestedCellIndices
            .Where(index => index < 0 || index >= _binding.CellCount)
            .Take(1)
            .ToArray();

        if (invalidCellIndices.Length > 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cellIndices),
                invalidCellIndices[0],
                $"Visual field cell index must be between 0 and {_binding.CellCount - 1}.");
        }

        return _dataReader.ReadSamples(_binding, requestedCellIndices, State.LastUpdatedTick);
    }

    // Whole-map diagnostic readback is intentionally outside the ordinary fire step.
    public TimberbornSmokeHeightTelemetry SnapshotSmokeHeight()
    {
        if (_binding is null) return TimberbornSmokeHeightTelemetry.Empty;
        if (State.SmokeHeightTelemetry is { } cached) return cached;
        uint? tick = State.LastUpdatedTick;
        TimberbornSmokeHeightTelemetry smokeHeightTelemetry = _dataReader.ReadSmokeHeightTelemetry(_binding, tick);
        State = State with { SmokeHeightTelemetry = smokeHeightTelemetry };
        _logSink.Info(
            "wildfire_timberborn_smoke_height_sampled " +
            $"tick={tick} " +
            $"smoke_cells={smokeHeightTelemetry.SmokeCellCount} " +
            $"ground_contact_smoke_cells={smokeHeightTelemetry.GroundContactSmokeCellCount} " +
            $"absolute_ground_smoke_cells={smokeHeightTelemetry.AbsoluteGroundSmokeCellCount} " +
            $"near_bottom_smoke_cells={smokeHeightTelemetry.NearBottomSmokeCellCount} " +
            $"lowest_smoke_z={smokeHeightTelemetry.LowestSmokeZ} " +
            $"highest_smoke_z={smokeHeightTelemetry.HighestSmokeZ} " +
            $"peak_smoke={smokeHeightTelemetry.PeakSmoke} " +
            $"smoke_cells_at_lowest_z={smokeHeightTelemetry.SmokeCellCountAtLowestZ} " +
            $"contaminated_smoke_cells={smokeHeightTelemetry.ContaminatedSmokeCellCount} " +
            $"source_smoke_cells={smokeHeightTelemetry.SourceSmokeCellCount} " +
            $"non_source_smoke_cells={smokeHeightTelemetry.NonSourceSmokeCellCount} " +
            $"non_source_ground_contact_smoke_cells={smokeHeightTelemetry.NonSourceGroundContactSmokeCellCount} " +
            $"max_non_source_smoke_distance_from_source={smokeHeightTelemetry.MaxNonSourceSmokeDistanceFromSource}");
        return smokeHeightTelemetry;
    }

    public void Unbind()
    {
        if (_binding is null)
        {
            return;
        }

        _binding = null;
        State = TimberbornGpuVisualFieldSurfaceState.Unbound;
        _logSink.Info("wildfire_timberborn_gpu_visual_field_surface_unbound");
    }
}

public sealed class TimberbornLiveGpuVisualFieldSurface : TimberbornGpuVisualFieldSurface
{
    public TimberbornLiveGpuVisualFieldSurface()
        : base(new UnityTimberbornFireLogSink(), new TimberbornComputeBufferVisualFieldDataReader())
    {
    }
}

public sealed class NullTimberbornGpuVisualFieldSurface : ITimberbornGpuVisualFieldSurface
{
    public static readonly NullTimberbornGpuVisualFieldSurface Instance = new();

    private NullTimberbornGpuVisualFieldSurface()
    {
    }

    public TimberbornGpuVisualFieldSurfaceState State => TimberbornGpuVisualFieldSurfaceState.Unbound;

    public bool TryGetBinding(out TimberbornGpuVisualFieldSurfaceBinding binding)
    {
        binding = null!;
        return false;
    }

    public void Bind(TimberbornGpuVisualFieldSurfaceBinding binding)
    {
    }

    public void MarkUpdated(uint tick)
    {
    }

    public IReadOnlyList<TimberbornGpuVisualFieldSample> InspectCells(IReadOnlyList<int> cellIndices)
    {
        return Array.Empty<TimberbornGpuVisualFieldSample>();
    }

    public TimberbornSmokeHeightTelemetry SnapshotSmokeHeight()
    {
        return TimberbornSmokeHeightTelemetry.Empty;
    }

    public void Unbind()
    {
    }
}

public sealed class TimberbornGpuVisualFieldSurfaceBindingLifecycle
{
    private readonly ITimberbornGpuVisualFieldSurface _surface;
    private TimberbornGpuVisualFieldSurfaceBinding _binding;
    private bool _isBound;

    public TimberbornGpuVisualFieldSurfaceBindingLifecycle(
        ITimberbornGpuVisualFieldSurface surface,
        object visualFieldsBuffer,
        object? atmosphericFieldsBuffer,
        object? companionFieldsBuffer,
        FireGrid grid,
        int strideBytes)
        : this(
            surface,
            visualFieldsBuffer,
            atmosphericFieldsBuffer,
            companionFieldsBuffer,
            grid.Width,
            grid.Height,
            grid.Depth,
            grid.CellCount,
            strideBytes)
    {
    }

    public TimberbornGpuVisualFieldSurfaceBindingLifecycle(
        ITimberbornGpuVisualFieldSurface surface,
        object visualFieldsBuffer,
        object? atmosphericFieldsBuffer,
        object? companionFieldsBuffer,
        int width,
        int height,
        int depth,
        int cellCount,
        int strideBytes)
    {
        _surface = surface ?? throw new ArgumentNullException(nameof(surface));
        _binding = new TimberbornGpuVisualFieldSurfaceBinding(
            visualFieldsBuffer,
            atmosphericFieldsBuffer,
            companionFieldsBuffer,
            width,
            height,
            depth,
            cellCount,
            strideBytes,
            TimberbornGpuVisualFieldChannels.All);
    }

    public TimberbornGpuVisualFieldSurfaceBindingLifecycle(
        ITimberbornGpuVisualFieldSurface surface,
        object visualFieldsBuffer,
        FireGrid grid,
        int strideBytes)
        : this(surface, visualFieldsBuffer, atmosphericFieldsBuffer: null, companionFieldsBuffer: null, grid, strideBytes)
    {
    }

    public TimberbornGpuVisualFieldSurfaceBindingLifecycle(
        ITimberbornGpuVisualFieldSurface surface,
        object visualFieldsBuffer,
        int width,
        int height,
        int depth,
        int cellCount,
        int strideBytes)
        : this(
            surface,
            visualFieldsBuffer,
            atmosphericFieldsBuffer: null,
            companionFieldsBuffer: null,
            width,
            height,
            depth,
            cellCount,
            strideBytes)
    {
    }

    public void Bind()
    {
        // Native surfaces publish before invoking diagnostics. Retain cleanup ownership
        // even when a callback throws after that publication.
        _isBound = true;
        _surface.Bind(_binding);
    }

    public void MarkUpdated(uint tick)
    {
        if (_isBound)
        {
            _surface.MarkUpdated(tick);
        }
    }

    public void UpdateTransportFieldsBuffer(object? transportFieldsBuffer)
    {
        if (_isBound)
        {
            _binding = _binding.WithTransportFieldsBuffer(transportFieldsBuffer);
            _surface.Bind(_binding);
        }
    }

    public void UpdateMaterialFieldsBuffer(object? materialFieldsBuffer)
    {
        if (_isBound)
        {
            _binding = _binding.WithMaterialFieldsBuffer(materialFieldsBuffer);
            _surface.Bind(_binding);
        }
    }

    public void UpdateAtmosphericFieldsBuffer(object? atmosphericFieldsBuffer)
    {
        UpdateTransportFieldsBuffer(atmosphericFieldsBuffer);
    }

    public void UpdateCompanionFieldsBuffer(object? companionFieldsBuffer)
    {
        UpdateMaterialFieldsBuffer(companionFieldsBuffer);
    }

    public void Unbind()
    {
        if (!_isBound)
        {
            return;
        }

        _surface.Unbind();
        _isBound = false;
    }
}
