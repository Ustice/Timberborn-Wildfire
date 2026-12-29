namespace Wildfire.Timberborn.Visuals;

public sealed class TimberbornGpuFieldRendererOptions
{
    public static readonly TimberbornGpuFieldRendererOptions Default = new();

    public TimberbornGpuFieldRendererOptions(
        int RegionSize = 1,
        int MaxUpdatedRegionsPerDispatch = 2048,
        float MinimumVisibleIntensity = 0.01f,
        bool AshOverlayEnabled = true,
        bool DebugOverlayEnabled = false,
        float DebugOverlayHeightOffset = 0.02f,
        float VisualIntensityScale = 1f,
        bool IndirectFireRendererActive = false)
    {
        if (RegionSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RegionSize), RegionSize, "Region size must be positive.");
        }

        if (MaxUpdatedRegionsPerDispatch <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MaxUpdatedRegionsPerDispatch),
                MaxUpdatedRegionsPerDispatch,
                "Updated region limit must be positive.");
        }

        if (MinimumVisibleIntensity < 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(MinimumVisibleIntensity),
                MinimumVisibleIntensity,
                "Minimum visible intensity cannot be negative.");
        }

        if (DebugOverlayHeightOffset < 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(DebugOverlayHeightOffset),
                DebugOverlayHeightOffset,
                "Debug overlay height offset cannot be negative.");
        }

        if (VisualIntensityScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(VisualIntensityScale),
                VisualIntensityScale,
                "Visual intensity scale must be positive.");
        }

        this.RegionSize = RegionSize;
        this.MaxUpdatedRegionsPerDispatch = MaxUpdatedRegionsPerDispatch;
        this.MinimumVisibleIntensity = MinimumVisibleIntensity;
        this.AshOverlayEnabled = AshOverlayEnabled;
        this.DebugOverlayEnabled = DebugOverlayEnabled;
        this.DebugOverlayHeightOffset = DebugOverlayHeightOffset;
        this.VisualIntensityScale = VisualIntensityScale;
        this.IndirectFireRendererActive = IndirectFireRendererActive;
    }

    public int RegionSize { get; }

    public int MaxUpdatedRegionsPerDispatch { get; }

    public float MinimumVisibleIntensity { get; }

    public bool AshOverlayEnabled { get; }

    public bool DebugOverlayEnabled { get; }

    public float DebugOverlayHeightOffset { get; }

    public float VisualIntensityScale { get; }

    // When true, fire/smoke/steam are rendered by TimberbornGpuIndirectFireRenderer; this
    // sink only needs to run for cells that carry ash (skipping the per-cell GetData stall
    // for every other visual-effect event).
    public bool IndirectFireRendererActive { get; }
}

public readonly record struct TimberbornGpuFieldRendererRegionState(
    int RegionId,
    uint Tick,
    int MinX,
    int MinY,
    int MinZ,
    int MaxX,
    int MaxY,
    int MaxZ,
    int SampleCount,
    float Fire,
    float Smoke,
    float Ash,
    float Steam,
    float Visibility,
    float HeatHaze,
    float Intensity);

public readonly record struct TimberbornGpuFieldRendererCounters(
    bool RendererEnabled,
    bool MaterialReady,
    bool VisualFieldSurfaceBound,
    int VisibleRegionCount,
    int UpdatedRegionCount,
    int LastNonZeroUpdatedRegionCount,
    int MaxUpdatedRegionCount,
    int DroppedRegionCount,
    int InvisibleRegionCount,
    int MaterialFailureCount,
    uint? LastUpdatedTick,
    uint? LastNonZeroUpdatedRegionTick);

public interface ITimberbornGpuFieldRendererCounterProvider
{
    TimberbornGpuFieldRendererCounters Counters { get; }
}

public readonly record struct TimberbornGpuFieldRendererPresentation(
    object? MaterialFieldsBuffer = null,
    object? TransportFieldsBuffer = null,
    int GridWidth = 0,
    int GridHeight = 0,
    int GridDepth = 0)
{
    internal bool HasFields => MaterialFieldsBuffer is not null && TransportFieldsBuffer is not null &&
        GridWidth > 0 && GridHeight > 0 && GridDepth > 0;

    // Buffer identities rotate every step. Only changes to the grid or the
    // immutable ground snapshots require new vertices and path triangles.
    internal AshOverlayLayout Layout => HasFields
        ? new(GridWidth, GridHeight, GridDepth, WorkedSoil, ScorchedSoil, PathPatches, FalloutLayers)
        : default;

    internal AshLayers? FalloutLayers { get; init; } = null;
    internal ScorchMark[] ScorchedSoil { get; init; } = Array.Empty<ScorchMark>();
    internal PathPatch[] PathPatches { get; init; } = Array.Empty<PathPatch>();
    internal int[] WorkedSoil { get; init; } = Array.Empty<int>();
    public object? CompanionFieldsBuffer => MaterialFieldsBuffer;

    public object? AtmosphericFieldsBuffer => TransportFieldsBuffer;
}

public interface ITimberbornGpuFieldRendererPresenter
{
    void SetView(float scale, int maxVisibleLevel);
    TimberbornGpuFieldRendererPresenterState State { get; }

    TimberbornGpuFieldRendererPresentationResult RenderRegions(
        IReadOnlyList<TimberbornGpuFieldRendererRegionState> regions);

    TimberbornGpuFieldRendererPresentationResult RenderPresentation(
        TimberbornGpuFieldRendererPresentation presentation);

    void Clear();
}

public readonly record struct TimberbornGpuFieldRendererPresenterState(
    bool RendererEnabled,
    bool MaterialReady);

public enum TimberbornGpuFieldRendererPresentationStatus
{
    Applied,
    Disabled,
    Failed,
}

public readonly record struct TimberbornGpuFieldRendererPresentationResult(
    TimberbornGpuFieldRendererPresentationStatus Status,
    string? Message = null)
{
    public static readonly TimberbornGpuFieldRendererPresentationResult Applied = new(
        TimberbornGpuFieldRendererPresentationStatus.Applied);

    public static TimberbornGpuFieldRendererPresentationResult Disabled(string message)
    {
        return new TimberbornGpuFieldRendererPresentationResult(
            TimberbornGpuFieldRendererPresentationStatus.Disabled,
            message);
    }

    public static TimberbornGpuFieldRendererPresentationResult Failed(string message)
    {
        return new TimberbornGpuFieldRendererPresentationResult(
            TimberbornGpuFieldRendererPresentationStatus.Failed,
            message);
    }
}

public sealed class TimberbornGpuFieldRendererSink :
    ITimberbornFireVisualEffectDispatchSink,
    ITimberbornGpuFieldRendererCounterProvider
{
    private readonly ITimberbornGpuVisualFieldSurface _visualFieldSurface;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly ITimberbornGpuFieldRendererPresenter _presenter;
    private int _materialFailuresThisDispatch;

    public TimberbornGpuFieldRendererSink(
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        ITimberbornFireLogSink logSink)
        : this(
            visualFieldSurface,
            logSink,
            TimberbornGpuFieldRendererOptions.Default,
            CreateDefaultPresenter(logSink, TimberbornGpuFieldRendererOptions.Default))
    {
    }

    public TimberbornGpuFieldRendererSink(
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        ITimberbornFireLogSink logSink,
        TimberbornGpuFieldRendererOptions options)
        : this(visualFieldSurface, logSink, options, CreateDefaultPresenter(logSink, options))
    {
    }

    public TimberbornGpuFieldRendererSink(
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        ITimberbornFireLogSink logSink,
        TimberbornGpuFieldRendererOptions options,
        ITimberbornGpuFieldRendererPresenter presenter)
    {
        _visualFieldSurface = visualFieldSurface ?? throw new ArgumentNullException(nameof(visualFieldSurface));
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        Options = options ?? throw new ArgumentNullException(nameof(options));
        _presenter = presenter ?? throw new ArgumentNullException(nameof(presenter));
    }

    public TimberbornGpuFieldRendererOptions Options { get; }
    internal void SetView(float scale, int maxVisibleLevel) => _presenter.SetView(scale, maxVisibleLevel);

    public TimberbornGpuFieldRendererCounters Counters => new(
        RendererEnabled: _presenter.State.RendererEnabled,
        MaterialReady: _presenter.State.MaterialReady,
        VisualFieldSurfaceBound: _visualFieldSurface.State.IsBound,
        VisibleRegionCount: 0,
        UpdatedRegionCount: 0,
        LastNonZeroUpdatedRegionCount: 0,
        MaxUpdatedRegionCount: 0,
        DroppedRegionCount: 0,
        InvisibleRegionCount: 0,
        MaterialFailureCount: _materialFailuresThisDispatch,
        LastUpdatedTick: null,
        LastNonZeroUpdatedRegionTick: null);

    private static ITimberbornGpuFieldRendererPresenter CreateDefaultPresenter(
        ITimberbornFireLogSink logSink,
        TimberbornGpuFieldRendererOptions options)
    {
        return options.DebugOverlayEnabled || options.AshOverlayEnabled
            ? new TimberbornUnityGpuFieldRendererPresenter(logSink, options)
            : NullTimberbornGpuFieldRendererPresenter.Instance;
    }

    public void BeginVisualEffectDispatch(uint tick)
    {
        _materialFailuresThisDispatch = 0;
    }

    public void UpdateVisualEffect(TimberbornFireVisualEffectEvent effectEvent)
    {
    }

    internal GroundScorch Scorch { get; } = new();
    private int[] _workedSoil = Array.Empty<int>();
    private AshLayers? _falloutLayers;

    internal void RefreshSoil(uint tick, int[] cells, AshLayers? falloutLayers = null, bool initial = false)
    {
        if (!initial && !Scorch.Dirty && _falloutLayers == falloutLayers && ReferenceEquals(_workedSoil, cells)) return;
        _falloutLayers = falloutLayers;
        _workedSoil = cells;
        CompleteVisualEffectDispatch(tick);
    }

    public void CompleteVisualEffectDispatch(uint tick)
    {
        bool hasRenderBinding = _visualFieldSurface.TryGetBinding(out TimberbornGpuVisualFieldSurfaceBinding renderBinding);
        TimberbornGpuFieldRendererPresentation presentation = new(
            MaterialFieldsBuffer: hasRenderBinding ? renderBinding.MaterialFieldsBuffer : null,
            TransportFieldsBuffer: hasRenderBinding ? renderBinding.TransportFieldsBuffer : null,
            GridWidth: hasRenderBinding ? renderBinding.Width : 0,
            GridHeight: hasRenderBinding ? renderBinding.Height : 0,
            GridDepth: hasRenderBinding ? renderBinding.Depth : 0)
        {
            WorkedSoil = _workedSoil,
            FalloutLayers = _falloutLayers,
            ScorchedSoil = Scorch.Cells,
            PathPatches = Scorch.PathPatches,
        };
        TimberbornGpuFieldRendererPresentationResult presentationResult = _presenter.RenderPresentation(presentation);
        if (presentationResult.Status == TimberbornGpuFieldRendererPresentationStatus.Failed)
        {
            _materialFailuresThisDispatch++;
            _logSink.Warning(
                "wildfire_timberborn_gpu_field_renderer_failed " +
                $"stage=presenter tick={tick} message=\"{EscapeLogValue(presentationResult.Message ?? "presentation failed")}\"");
        }

        _logSink.StepInfo(
            "wildfire_timberborn_gpu_field_renderer_updated " +
            $"tick={tick} " +
            $"material_failures={_materialFailuresThisDispatch} " +
            $"renderer_enabled={_presenter.State.RendererEnabled.ToString().ToLowerInvariant()} " +
            $"material_ready={_presenter.State.MaterialReady.ToString().ToLowerInvariant()} " +
            $"visual_field_surface_bound={_visualFieldSurface.State.IsBound.ToString().ToLowerInvariant()}");
    }

    public void Clear()
    {
        Scorch.Clear();
        _workedSoil = Array.Empty<int>();
        _falloutLayers = null;
        _materialFailuresThisDispatch = 0;
        try
        {
            _presenter.Clear();
        }
        catch (Exception exception)
        {
            _materialFailuresThisDispatch++;
            _logSink.Warning(
                "wildfire_timberborn_gpu_field_renderer_failed " +
                $"stage=clear message=\"{EscapeLogValue(exception.Message)}\"");
        }
    }

    private static string EscapeLogValue(string value)
    {
        return value.Replace('\\', '/').Replace('"', '\'');
    }
}

public sealed class TimberbornUnityGpuFieldRendererPresenter : ITimberbornGpuFieldRendererPresenter
{
    private readonly ITimberbornFireLogSink _logSink;
    private readonly float _heightOffset;
    private readonly bool _debugOverlayEnabled;
    private float _visualIntensityScale;
    private int _maxVisibleLevel = int.MaxValue;
    private AshOverlayResources? _resources;
    private AshOverlayLayout? _geometry;
    private int _materialFailureCount;

    public TimberbornUnityGpuFieldRendererPresenter(ITimberbornFireLogSink logSink)
        : this(logSink, TimberbornGpuFieldRendererOptions.Default)
    {
    }

    public TimberbornUnityGpuFieldRendererPresenter(
        ITimberbornFireLogSink logSink,
        TimberbornGpuFieldRendererOptions options)
    {
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        TimberbornGpuFieldRendererOptions resolvedOptions =
            options ?? throw new ArgumentNullException(nameof(options));
        _visualIntensityScale = resolvedOptions.VisualIntensityScale;
        _heightOffset = resolvedOptions.DebugOverlayHeightOffset;
        _debugOverlayEnabled = resolvedOptions.DebugOverlayEnabled;
    }

    public TimberbornGpuFieldRendererPresenterState State => new(
        RendererEnabled: true,
        MaterialReady: _resources is not null && _materialFailureCount == 0);

    public TimberbornGpuFieldRendererPresentationResult RenderRegions(
        IReadOnlyList<TimberbornGpuFieldRendererRegionState> regions)
    {
        return RenderPresentation(new TimberbornGpuFieldRendererPresentation());
    }

    public TimberbornGpuFieldRendererPresentationResult RenderPresentation(
        TimberbornGpuFieldRendererPresentation presentation)
    {
        try
        {
            _resources ??= new AshOverlayResources(_logSink, _debugOverlayEnabled, _visualIntensityScale, _maxVisibleLevel);
            _resources.BindFields(presentation);
            var layout = presentation.Layout;
            if (_geometry != layout)
            {
                _geometry = null;
                _resources.Upload(AshOverlayGeometry.Build(presentation, _heightOffset, _debugOverlayEnabled));
                _geometry = layout;
            }
            _resources.SetActive(ShouldActivateRootForPresentation(presentation, _debugOverlayEnabled));

            return TimberbornGpuFieldRendererPresentationResult.Applied;
        }
        catch (Exception exception)
        {
            _materialFailureCount++;
            return TimberbornGpuFieldRendererPresentationResult.Failed(exception.Message);
        }
    }

    public static bool ShouldActivateRootForPresentation(
        TimberbornGpuFieldRendererPresentation presentation,
        bool debugOverlayEnabled)
        => presentation.HasFields;

    public void SetView(float scale, int maxVisibleLevel)
    {
        if (scale == _visualIntensityScale && maxVisibleLevel == _maxVisibleLevel) return;
        _visualIntensityScale = scale;
        _maxVisibleLevel = maxVisibleLevel;
        _resources?.SetView(scale, maxVisibleLevel);
    }

    public void Clear()
    {
        var resources = _resources;
        _resources = null;
        _geometry = null;
        _materialFailureCount = 0;
        resources?.Dispose();
    }
}

public sealed class NullTimberbornGpuFieldRendererPresenter : ITimberbornGpuFieldRendererPresenter
{
    public void SetView(float scale, int maxVisibleLevel) { }
    public static readonly NullTimberbornGpuFieldRendererPresenter Instance = new();

    private NullTimberbornGpuFieldRendererPresenter()
    {
    }

    public TimberbornGpuFieldRendererPresenterState State => new(
        RendererEnabled: false,
        MaterialReady: false);

    public TimberbornGpuFieldRendererPresentationResult RenderRegions(
        IReadOnlyList<TimberbornGpuFieldRendererRegionState> regions)
    {
        return TimberbornGpuFieldRendererPresentationResult.Disabled("null_presenter");
    }

    public TimberbornGpuFieldRendererPresentationResult RenderPresentation(
        TimberbornGpuFieldRendererPresentation presentation)
    {
        return TimberbornGpuFieldRendererPresentationResult.Disabled("null_presenter");
    }

    public void Clear()
    {
    }
}

public sealed class TimberbornCompositeFireVisualEffectSink : ITimberbornFireVisualEffectDispatchSink
{
    private readonly IReadOnlyList<ITimberbornFireVisualEffectSink> _sinks;

    public TimberbornCompositeFireVisualEffectSink(params ITimberbornFireVisualEffectSink[] sinks)
    {
        _sinks = (sinks ?? throw new ArgumentNullException(nameof(sinks)))
            .Where(static sink => sink is not null)
            .ToArray();
    }

    public void BeginVisualEffectDispatch(uint tick)
    {
        _sinks
            .OfType<ITimberbornFireVisualEffectDispatchSink>()
            .ToList()
            .ForEach(sink => sink.BeginVisualEffectDispatch(tick));
    }

    public void UpdateVisualEffect(TimberbornFireVisualEffectEvent effectEvent)
    {
        _sinks
            .ToList()
            .ForEach(sink => sink.UpdateVisualEffect(effectEvent));
    }

    public void CompleteVisualEffectDispatch(uint tick)
    {
        _sinks
            .OfType<ITimberbornFireVisualEffectDispatchSink>()
            .ToList()
            .ForEach(sink => sink.CompleteVisualEffectDispatch(tick));
    }
}
