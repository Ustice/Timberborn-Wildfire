using System.IO;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Visuals;

public sealed class TimberbornGpuIndirectFireRendererOptions
{
    public static readonly TimberbornGpuIndirectFireRendererOptions Default = new();

    public TimberbornGpuIndirectFireRendererOptions(float VisualIntensityScale = 1f)
    {
        if (VisualIntensityScale <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(VisualIntensityScale),
                VisualIntensityScale,
                "Visual intensity scale must be positive.");
        }

        this.VisualIntensityScale = VisualIntensityScale;
    }

    public float VisualIntensityScale { get; }
}

// Renders fire, smoke, and steam directly from the GPU simulation buffers via
// Graphics.DrawProceduralIndirect — no CPU readback, no mesh rebuilds per frame.
//
// Flame:  5 tongue slots per visible cell, each a bent 4-faced pyramid (36 verts). Additive blend.
// Smoke:  SmokePuffsPerCell staggered billboard quads per visible cell, alpha blended.
// Steam:  SteamPuffsPerCell rising billboard quads per visible cell, alpha blended.
//
// A smoothing compute pass runs each frame, lerping a _SmoothedFields buffer toward
// the live sim values so intensities ramp up/down rather than popping. That pass
// also appends visible cell indices for each effect and drives the indirect counts.
//
// Initialize() is called once after the simulator is created with a valid grid.
// OnUpdate is called every game frame to run the smoothing pass and issue draw calls.
public sealed class TimberbornGpuIndirectFireRenderer : IDisposable
{
    public const string MacBundleName = "wildfire_effects_mac";
    public const string WindowsBundleName = "wildfire_effects_win";
    public const string PrivateBundleDirectoryName = "ComputeShaders";

    private const int MaxTonguesPerCell  = 5;
    private const int VertsPerTongue     = 36;  // 4 pyramid faces × 9 verts (bottom quad + top tri)
    private const int VertsPerCloud      = 6;
    private const int SmokePuffsPerCell  = 8;
    private const int SteamPuffsPerCell  = 8;
    private const float SmokeRadius = 1.38f;
    private const float SmokeHeightOffset = 3.55f;
    private const float SmokeMaxOpacity = 0.74f;
    private const float SteamColorRed = 0.92f;
    private const float SteamColorGreen = 0.98f;
    private const float SteamColorBlue = 1.0f;
    private const float SteamRadius = 1.18f;
    private const float SteamHeightOffset = 0.08f;
    private const float SteamMaxHeight = 2.85f;
    private const float SteamMaxOpacity = 0.72f;

    // Asymmetric smoothing rates (exponential lerp per second).
    // Fast ramp-up for immediate ignition feedback; slow ramp-down for particle-lifetime feel.
    private const float FireUpSpeed   = 4.0f;
    private const float FireDownSpeed = 2.0f;
    private const float SmokeUpSpeed  = 2.8f;
    private const float SmokeDownSpeed = 0.72f;
    private const float SteamUpSpeed  = 3.10f;
    private const float SteamDownSpeed = 0.70f;

    private readonly TimberbornComputeFireSimulator _simulator;
    private readonly FireGrid _grid;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly ITimberbornWindProvider _windProvider;
    private readonly TimberbornGpuIndirectFireRendererOptions _options;

    private ComputeBuffer? _cellPositionsBuffer;
    private ComputeBuffer? _smoothedFieldsBuffer;
    private ComputeBuffer? _visibleFlameCells;
    private ComputeBuffer? _visibleSmokeCells;
    private ComputeBuffer? _visibleSteamCells;
    private ComputeBuffer? _flameArgsBuffer;
    private ComputeBuffer? _smokeArgsBuffer;
    private ComputeBuffer? _steamArgsBuffer;
    private Material?      _flameMaterial;
    private Material?      _smokeMaterial;
    private Material?      _steamMaterial;
    private Texture2D?     _cloudNoise;
    private ComputeShader? _smoothingShader;
    private readonly Queue<int> _flashes = new();
#if WILDFIRE_VERIFY_PROJECTION
    private int _tankFlashes;
#endif
    private int _flashKernel;
    private int            _smoothingKernel;
    private int            _smokeCompactionKernel;
    private AssetBundle?   _bundle;
    private Bounds         _gridBounds;
    private bool           _initialized;
    private bool           _disposed;
    private float          _appliedVisualIntensity = -1f;
    private TimberbornCloudComposite? _cloudComposite;
    private readonly FireVisualActivity _activity = new(Math.Min(FireDownSpeed, Math.Min(SmokeDownSpeed, SteamDownSpeed)));
    private bool _suspended;
    private StumpFlameAnchors? _stumps;
    private TimberbornRuntimeBurnedTextureDeriver? _burnedTextures;

    internal StructureScorch? Scorch { get; private set; }

    internal void AttachBurnPresentation(StumpFlameAnchors stumps, TimberbornRuntimeBurnedTextureDeriver textures)
    {
        _stumps = stumps;
        _burnedTextures = textures;
        if (_bundle!.GetAllAssetNames().Any(p => p.EndsWith("/wildfirechar.shader", StringComparison.OrdinalIgnoreCase)))
        {
            textures.UseShader(LoadShader("WildfireChar"));
            Scorch = new StructureScorch(textures.ScorchWood, _logSink);
        }
    }

    internal void SetVisualIntensityScale(float scale)
    {
        if (!_initialized || scale == _appliedVisualIntensity) return;
        _smokeMaterial!.SetFloat("_MaxOpacity", Math.Clamp(SmokeMaxOpacity * scale, 0f, 1f));
        _steamMaterial!.SetFloat("_MaxOpacity", Math.Clamp(SteamMaxOpacity * scale, 0f, 1f));
        _flameMaterial!.SetFloat("_VisualIntensity", scale);
        _appliedVisualIntensity = scale;
        _logSink.Info(FormattableString.Invariant($"wildfire_timberborn_visual_intensity_applied scale={scale:F2}"));
    }

    public TimberbornGpuIndirectFireRenderer(
        TimberbornComputeFireSimulator simulator,
        FireGrid grid,
        ITimberbornFireLogSink logSink)
        : this(simulator, grid, logSink, NullTimberbornWindProvider.Instance, TimberbornGpuIndirectFireRendererOptions.Default)
    {
    }

    public TimberbornGpuIndirectFireRenderer(
        TimberbornComputeFireSimulator simulator,
        FireGrid grid,
        ITimberbornFireLogSink logSink,
        ITimberbornWindProvider windProvider)
        : this(simulator, grid, logSink, windProvider, TimberbornGpuIndirectFireRendererOptions.Default)
    {
    }

    public TimberbornGpuIndirectFireRenderer(
        TimberbornComputeFireSimulator simulator,
        FireGrid grid,
        ITimberbornFireLogSink logSink,
        ITimberbornWindProvider windProvider,
        TimberbornGpuIndirectFireRendererOptions options)
    {
        _simulator = simulator ?? throw new ArgumentNullException(nameof(simulator));
        _grid = grid;
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        _windProvider = windProvider ?? throw new ArgumentNullException(nameof(windProvider));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public bool IsInitialized => _initialized;

    public void Initialize()
    {
        if (_disposed || _initialized)
        {
            return;
        }

        try
        {
            LoadBundle();
            BuildCellPositionsBuffer();
            BuildSmoothedFieldsBuffer();
            BuildIndirectArgsBuffers();
            BuildMaterials();
            _cloudComposite = new TimberbornCloudComposite(_smokeMaterial!, _steamMaterial!,
                _smokeArgsBuffer!, _steamArgsBuffer!, _logSink);
            LoadSmoothingShader();
            _gridBounds = ComputeGridBounds();
            _initialized = true;
            _logSink.Info(
                "wildfire_timberborn_gpu_indirect_renderer_initialized " +
                $"cell_count={_grid.CellCount} " +
                $"width={_grid.Width} height={_grid.Height} depth={_grid.Depth} " +
                $"visual_intensity_scale={_options.VisualIntensityScale:F2}");
            _logSink.Info(
                "wildfire_timberborn_gpu_indirect_renderer_smoke_tuning " +
                $"puffs_per_cell={SmokePuffsPerCell} " +
                $"radius={SmokeRadius:F2} " +
                $"height_offset={SmokeHeightOffset:F2} " +
                $"max_opacity={SmokeMaxOpacity:F2} " +
                $"up_speed={SmokeUpSpeed:F2} " +
                $"down_speed={SmokeDownSpeed:F2}");
            _logSink.Info(
                "wildfire_timberborn_gpu_indirect_renderer_steam_tuning " +
                "field_source=atmospheric_fields clean=true contaminated=false " +
                $"puffs_per_cell={SteamPuffsPerCell} " +
                $"base_color={SteamColorRed:F2},{SteamColorGreen:F2},{SteamColorBlue:F2} " +
                $"radius={SteamRadius:F2} " +
                $"height_offset={SteamHeightOffset:F2} " +
                $"max_height={SteamMaxHeight:F2} " +
                $"max_opacity={SteamMaxOpacity:F2} " +
                $"up_speed={SteamUpSpeed:F2} " +
                $"down_speed={SteamDownSpeed:F2}");
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                "wildfire_timberborn_gpu_indirect_renderer_init_failed " +
                $"message=\"{EscapeLogValue(exception.Message)}\"");
            DisposeGpuResources();
        }
    }

    internal void FlashFlame(int cell, bool fromTank)
    {
        if (!_initialized || _flashKernel < 0) return;
        _flashes.Enqueue(cell);
#if WILDFIRE_VERIFY_PROJECTION
        if (fromTank) _tankFlashes++;
#endif
    }

    public void OnUpdate(int maxVisibleLevel)
    {
        if (!_initialized)
        {
            return;
        }

        Scorch?.Advance();
        float elapsed = Time.deltaTime;
        if (!_activity.ShouldRender(_simulator.HasStationaryField(), _flashes.Count > 0, elapsed))
        {
            if (!_suspended)
            {
                _cloudComposite!.Suspend();
                _suspended = true;
                _logSink.StepInfo("wildfire_visuals_idle");
            }
            return;
        }
        if (_suspended)
        {
            _suspended = false;
            _logSink.StepInfo("wildfire_visuals_resumed");
        }

        // The atmospheric buffer swaps each simulation tick; re-bind before the smoothing dispatch.
        ComputeBuffer atmosphericBuffer = _simulator.CurrentTransportFieldsBuffer;
        _smoothingShader!.SetBuffer(_smoothingKernel, "_AtmosphericFields", atmosphericBuffer);
        _smoothingShader.SetFloat("_DeltaTime", elapsed);
        int layers = Math.Clamp(maxVisibleLevel, -1, _grid.Depth - 1) + 1;
        _smoothingShader.SetInt("_VisibleCellCount", layers * _grid.Width * _grid.Height);

#if WILDFIRE_VERIFY_PROJECTION
        int cores = _flashes.Count - _tankFlashes;
        if (cores > 0) Debug.Log($"wildfire_core_flash cells={cores}");
        if (_tankFlashes > 0) Debug.Log($"wildfire_tank_flash cells={_tankFlashes}");
        _tankFlashes = 0;
#endif
        while (_flashes.Count > 0)
        {
            _smoothingShader.SetInt("_FlashCell", _flashes.Dequeue());
            _smoothingShader.Dispatch(_flashKernel, 1, 1, 1);
        }

        // Smooth visual intensities toward live sim values (ramp-up/ramp-down).
        int threadGroups = (_grid.CellCount + 63) / 64;
        _visibleFlameCells!.SetCounterValue(0);
        _visibleSmokeCells!.SetCounterValue(0);
        _visibleSteamCells!.SetCounterValue(0);
        _smoothingShader.Dispatch(_smoothingKernel, threadGroups, 1, 1);
        _smoothingShader.Dispatch(_smokeCompactionKernel, threadGroups, 1, 1);
        // GPU count writes only the instance-count word. Each instance is one visible
        // cell; its vertices contain all tongue/puff slots. No CPU readback is needed.
        ComputeBuffer.CopyCount(_visibleFlameCells, _flameArgsBuffer!, sizeof(uint));
        ComputeBuffer.CopyCount(_visibleSmokeCells, _smokeArgsBuffer!, sizeof(uint));
        ComputeBuffer.CopyCount(_visibleSteamCells, _steamArgsBuffer!, sizeof(uint));

        BindWind();
        (_stumps ??= new()).Bind(_flameMaterial!, _simulator.MaterialTargetsBuffer);

        // GPU-driven draw calls — no per-frame CPU work below this line.
        Graphics.DrawProceduralIndirect(
            _flameMaterial!, _gridBounds, MeshTopology.Triangles, _flameArgsBuffer!);
        _cloudComposite!.Update(_appliedVisualIntensity > 0 ? _appliedVisualIntensity : _options.VisualIntensityScale);
    }

    public void SeedSmoothedFieldsFromRestoredBuffers(uint tick)
    {
        if (!_initialized)
        {
            return;
        }

        Vector4[] visualFields = new Vector4[_grid.CellCount];
        uint[] atmosphericFields = new uint[_grid.CellCount];
        _simulator.VisualFieldsBuffer.GetData(visualFields);
        _simulator.CurrentAtmosphericFieldsBuffer.GetData(atmosphericFields);

        Vector4[] smoothedFields = visualFields
            .Select((visualField, index) =>
            {
                WildfireTransportFieldState atmospheric = WildfireTransportFieldState.Unpack(atmosphericFields[index]);
                return new Vector4(
                    visualField.x,
                    visualField.y,
                    atmospheric.SmokeContamination / 7f,
                    atmospheric.Steam / 7f);
            })
            .ToArray();

        _smoothedFieldsBuffer!.SetData(smoothedFields);
        _activity.MarkActive();
        _logSink.Info(
            "wildfire_timberborn_gpu_indirect_renderer_seeded " +
            $"tick={tick} " +
            $"cell_count={_grid.CellCount}");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        DisposeGpuResources();
        UnloadBundle();
        _initialized = false;
        _disposed = true;
    }

    private void LoadBundle()
    {
        string bundleName = Application.platform switch
        {
            RuntimePlatform.OSXEditor or RuntimePlatform.OSXPlayer => MacBundleName,
            RuntimePlatform.WindowsEditor or RuntimePlatform.WindowsPlayer => WindowsBundleName,
            _ => throw new PlatformNotSupportedException(
                $"Wildfire effects AssetBundle is not packaged for Unity platform {Application.platform}."),
        };

        string bundlePath = GetBundlePath(bundleName);
        _logSink.Info(
            $"wildfire_timberborn_effects_bundle_load_started bundle={bundleName} path=\"{bundlePath}\"");

        if (!File.Exists(bundlePath))
        {
            throw new FileNotFoundException(
                "Wildfire effects shader AssetBundle was not deployed.", bundlePath);
        }

        _bundle = WildfireAssetBundles.Load(bundlePath);
        if (_bundle == null)
        {
            throw new InvalidOperationException(
                $"Unity could not load the Wildfire effects AssetBundle at '{bundlePath}'.");
        }

        _logSink.Info(
            $"wildfire_timberborn_effects_bundle_loaded bundle={bundleName}");
    }

    private void BuildCellPositionsBuffer()
    {
        int width  = _grid.Width;
        int height = _grid.Height;
        int depth  = _grid.Depth;
        int cellCount = _grid.CellCount;

        Vector3[] positions = new Vector3[cellCount];
        for (int z = 0; z < depth; z++)
        {
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int idx = x + y * width + z * width * height;
                    // Timberborn (x=east, y=north, z=level) → Unity world (x=east, y=up, z=north)
                    positions[idx] = new Vector3(x + 0.5f, z, y + 0.5f);
                }
            }
        }

        _cellPositionsBuffer = new ComputeBuffer(cellCount, sizeof(float) * 3, ComputeBufferType.Structured);
        _cellPositionsBuffer.SetData(positions);
        _cellPositionsBuffer.name = "wildfire.cell_world_positions";
    }

    private void BuildSmoothedFieldsBuffer()
    {
        // float4 per cell: (smoothedFire, smoothedSmoke, smoothedSmokeContam, smoothedSteam).
        // Starts at zero; the smoothing compute fills it each frame.
        _smoothedFieldsBuffer = new ComputeBuffer(_grid.CellCount, sizeof(float) * 4, ComputeBufferType.Structured);
        _smoothedFieldsBuffer.name = "wildfire.smoothed_fields";
        _smoothedFieldsBuffer.SetData(new Vector4[_grid.CellCount]);
        _visibleFlameCells = new ComputeBuffer(_grid.CellCount, sizeof(uint), ComputeBufferType.Append);
        _visibleSmokeCells = new ComputeBuffer(_grid.CellCount, sizeof(uint), ComputeBufferType.Append);
        _visibleSteamCells = new ComputeBuffer(_grid.CellCount, sizeof(uint), ComputeBufferType.Append);
    }

    private void BuildIndirectArgsBuffers()
    {
        // DrawProceduralIndirect non-indexed args: [vertexCount, instanceCount, startVertex, startInstance]
        _flameArgsBuffer = new ComputeBuffer(4, sizeof(uint), ComputeBufferType.IndirectArguments);
        _flameArgsBuffer.SetData(new uint[]
        {
            (uint)(VertsPerTongue * MaxTonguesPerCell),
            0u,
            0u,
            0u,
        });
        _flameArgsBuffer.name = "wildfire.flame_indirect_args";

        _smokeArgsBuffer = new ComputeBuffer(4, sizeof(uint), ComputeBufferType.IndirectArguments);
        _smokeArgsBuffer.SetData(new uint[]
        {
            (uint)(VertsPerCloud * SmokePuffsPerCell),
            0u,
            0u,
            0u,
        });
        _smokeArgsBuffer.name = "wildfire.smoke_indirect_args";

        _steamArgsBuffer = new ComputeBuffer(4, sizeof(uint), ComputeBufferType.IndirectArguments);
        _steamArgsBuffer.SetData(new uint[]
        {
            (uint)(VertsPerCloud * SteamPuffsPerCell),
            0u,
            0u,
            0u,
        });
        _steamArgsBuffer.name = "wildfire.steam_indirect_args";
    }

    private void BuildMaterials()
    {
        Shader flameShader = LoadShader("WildfireFlame");
        Shader cloudShader = LoadShader("WildfireCloud");
        _cloudNoise = TimberbornCloudNoise.CreateTexture();

        _flameMaterial = new Material(flameShader) { name = "wildfire_flame" };
        _flameMaterial.SetBuffer("_VisibleCells", _visibleFlameCells!);
        _flameMaterial.SetBuffer("_SmoothedFields",     _smoothedFieldsBuffer!);
        _flameMaterial.SetBuffer("_CellWorldPositions", _cellPositionsBuffer!);

        _smokeMaterial = new Material(cloudShader) { name = "wildfire_smoke" };
        _smokeMaterial.SetTexture("_NoiseTexture", _cloudNoise);
        _smokeMaterial.SetVector("_GridSize", new Vector4(_grid.Width, _grid.Height, _grid.Depth, 0));
        _smokeMaterial.SetBuffer("_VisibleCells", _visibleSmokeCells!);
        _smokeMaterial.SetBuffer("_SmoothedFields",     _smoothedFieldsBuffer!);
        _smokeMaterial.SetBuffer("_CellWorldPositions", _cellPositionsBuffer!);
        _smokeMaterial.SetColor("_BaseColor",   new Color(0.34f, 0.35f, 0.34f));
        _smokeMaterial.SetColor("_ContamColor", new Color(0.35f, 0.05f, 0.10f));  // burgundy
        _smokeMaterial.SetFloat("_Radius",        SmokeRadius);
        _smokeMaterial.SetFloat("_HeightOffset",  SmokeHeightOffset);
        _smokeMaterial.SetFloat("_MaxOpacity",    Math.Clamp(SmokeMaxOpacity * _options.VisualIntensityScale, 0f, 1f));
        _smokeMaterial.SetFloat("_IsSteam",       0f);
        _smokeMaterial.SetFloat("_PuffsPerCell",  (float)SmokePuffsPerCell);

        _steamMaterial = new Material(cloudShader) { name = "wildfire_steam" };
        _steamMaterial.SetTexture("_NoiseTexture", _cloudNoise);
        _steamMaterial.SetBuffer("_VisibleCells", _visibleSteamCells!);
        _steamMaterial.SetBuffer("_SmoothedFields",     _smoothedFieldsBuffer!);
        _steamMaterial.SetBuffer("_CellWorldPositions", _cellPositionsBuffer!);
        _steamMaterial.SetColor(
            "_BaseColor",
            new Color(SteamColorRed, SteamColorGreen, SteamColorBlue));
        _steamMaterial.SetFloat("_Radius",        SteamRadius);
        _steamMaterial.SetFloat("_HeightOffset",  SteamHeightOffset);  // steam starts near ground
        _steamMaterial.SetFloat("_MaxSteamHeight", SteamMaxHeight);
        _steamMaterial.SetFloat("_MaxOpacity",    Math.Clamp(SteamMaxOpacity * _options.VisualIntensityScale, 0f, 1f));
        _steamMaterial.SetFloat("_IsSteam",       1f);
        _steamMaterial.SetFloat("_PuffsPerCell",  (float)SteamPuffsPerCell);
    }

    private void BindWind()
    {
        FireSimWind wind = _windProvider.CurrentWind.Normalized();
        Vector4 cloudWind = new(wind.DirectionX, wind.DirectionY, wind.Strength, 0f);
        _smokeMaterial!.SetVector("_Wind", cloudWind);
        _steamMaterial!.SetVector("_Wind", cloudWind);
    }

    private void LoadSmoothingShader()
    {
        _smoothingShader = LoadComputeShader("WildfireSmoothing");
        _flashKernel = _smoothingShader.HasKernel("FlashCore") ? _smoothingShader.FindKernel("FlashCore") : -1;
        if (_flashKernel >= 0) _smoothingShader.SetBuffer(_flashKernel, "_SmoothedFields", _smoothedFieldsBuffer!);
        else _logSink.Warning("wildfire_core_flash_unavailable update=effects_bundle");
        _smoothingKernel = _smoothingShader.FindKernel("SmoothFields");
        _smokeCompactionKernel = _smoothingShader.FindKernel("CompactSmoke");
        _smoothingShader.SetInts("_GridSize", _grid.Width, _grid.Height, _grid.Depth);
        _smoothingShader.SetBuffer(_smokeCompactionKernel, "_SmoothedFields", _smoothedFieldsBuffer!);
        _smoothingShader.SetBuffer(_smokeCompactionKernel, "_VisibleSmokeCells", _visibleSmokeCells!);

        _smoothingShader.SetBuffer(_smoothingKernel, "_VisualFields",   _simulator.VisualFieldsBuffer);
        _smoothingShader.SetBuffer(_smoothingKernel, "_SmoothedFields", _smoothedFieldsBuffer!);
        _smoothingShader.SetBuffer(_smoothingKernel, "_VisibleFlameCells", _visibleFlameCells!);
        _smoothingShader.SetBuffer(_smoothingKernel, "_VisibleSteamCells", _visibleSteamCells!);
        _smoothingShader.SetInt(   "_CellCount",   _grid.CellCount);
        _smoothingShader.SetFloat( "_FireUpSpeed",   FireUpSpeed);
        _smoothingShader.SetFloat( "_FireDownSpeed", FireDownSpeed);
        _smoothingShader.SetFloat( "_SmokeUpSpeed",  SmokeUpSpeed);
        _smoothingShader.SetFloat( "_SmokeDownSpeed",SmokeDownSpeed);
        _smoothingShader.SetFloat( "_SteamUpSpeed",  SteamUpSpeed);
        _smoothingShader.SetFloat( "_SteamDownSpeed",SteamDownSpeed);
    }

    private Shader LoadShader(string assetName)
    {
        string path = FindAssetPath(assetName + ".shader");
        Shader? shader = _bundle!.LoadAsset<Shader>(path);
        if (shader == null)
        {
            throw new InvalidOperationException(
                $"Unity loaded '{path}' but it was not a valid Shader asset.");
        }

        _logSink.Info($"wildfire_timberborn_effects_shader_loaded name={assetName}");
        return shader;
    }

    private ComputeShader LoadComputeShader(string assetName)
    {
        string path = FindAssetPath(assetName + ".compute");
        ComputeShader? shader = _bundle!.LoadAsset<ComputeShader>(path);
        if (shader == null)
        {
            throw new InvalidOperationException(
                $"Unity loaded '{path}' but it was not a valid ComputeShader asset.");
        }

        _logSink.Info($"wildfire_timberborn_effects_compute_loaded name={assetName}");
        return shader;
    }

    private string FindAssetPath(string fileName)
    {
        string[] assetPaths = _bundle!.GetAllAssetNames();
        string? path = assetPaths.FirstOrDefault(p =>
            p.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));

        if (path is null)
        {
            throw new InvalidOperationException(
                $"Wildfire effects AssetBundle did not contain {fileName}. " +
                $"Assets: {string.Join(",", assetPaths)}");
        }

        return path;
    }

    private Bounds ComputeGridBounds()
    {
        float cx = _grid.Width  * 0.5f;
        float cz = _grid.Height * 0.5f;
        float cy = _grid.Depth  * 0.5f + 2f;
        Vector3 center = new(cx, cy, cz);
        Vector3 size   = new(_grid.Width + 2f, _grid.Depth + 6f, _grid.Height + 2f);
        return new Bounds(center, size);
    }

    private void DisposeGpuResources()
    {
        _cloudComposite?.Dispose();
        _cloudComposite = null;
        _stumps?.Dispose();
        _stumps = null;
        Scorch?.Dispose();
        Scorch = null;
        _burnedTextures?.Dispose();
        _burnedTextures = null;
        _cellPositionsBuffer?.Dispose();
        _smoothedFieldsBuffer?.Dispose();
        _visibleFlameCells?.Dispose();
        _visibleSmokeCells?.Dispose();
        _visibleSteamCells?.Dispose();
        _visibleFlameCells = null;
        _visibleSmokeCells = null;
        _visibleSteamCells = null;
        _flameArgsBuffer?.Dispose();
        _smokeArgsBuffer?.Dispose();
        _steamArgsBuffer?.Dispose();
        _cellPositionsBuffer  = null;
        _smoothedFieldsBuffer = null;
        _flameArgsBuffer      = null;
        _smokeArgsBuffer      = null;
        _steamArgsBuffer      = null;
        _smoothingShader      = null;

        DestroyMaterial(ref _flameMaterial);
        DestroyMaterial(ref _smokeMaterial);
        DestroyMaterial(ref _steamMaterial);
        if (_cloudNoise != null) UnityEngine.Object.Destroy(_cloudNoise);
        _cloudNoise = null;
    }

    private static void DestroyMaterial(ref Material? material)
    {
        if (material != null)
        {
            UnityEngine.Object.Destroy(material);
            material = null;
        }
    }

    private void UnloadBundle()
    {
        AssetBundle? bundle = _bundle;
        _bundle = null;
        if (bundle == null)
        {
            return;
        }

        try
        {
            bundle.Unload(unloadAllLoadedObjects: true);
        }
        catch (NullReferenceException exception)
        {
            LogBundleUnloadSkipped(exception);
        }
        catch (MissingReferenceException exception)
        {
            LogBundleUnloadSkipped(exception);
        }
    }

    private void LogBundleUnloadSkipped(Exception exception)
    {
        _logSink.Warning(
            "wildfire_timberborn_effects_bundle_unload_skipped " +
            $"reason=unity_teardown exception={exception.GetType().Name} " +
            $"message=\"{EscapeLogValue(exception.Message)}\"");
    }

    private static string GetBundlePath(string bundleName)
    {
        string? assemblyDir = TryGetDirectoryName(typeof(WildfireConfigurator).Assembly.Location);
        string? modDir = TryGetParentDirectory(assemblyDir);
        if (modDir != null)
        {
            string candidate = Path.Combine(modDir, PrivateBundleDirectoryName, bundleName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        string home = Environment.GetEnvironmentVariable("HOME") ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(home))
        {
            string candidate = Path.Combine(
                home, "Documents", "Timberborn", "Mods", "Wildfire",
                PrivateBundleDirectoryName, bundleName);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrWhiteSpace(docs))
        {
            return Path.Combine(
                docs, "Timberborn", "Mods", "Wildfire",
                PrivateBundleDirectoryName, bundleName);
        }

        throw new InvalidOperationException(
            $"Could not resolve a path for Wildfire effects AssetBundle '{bundleName}'.");
    }

    private static string? TryGetDirectoryName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            string resolved = Path.IsPathRooted(path) ? path : Path.GetFullPath(path);
            string? dir = Path.GetDirectoryName(resolved);
            return string.IsNullOrWhiteSpace(dir) ? null : dir;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetParentDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Directory.GetParent(path)?.FullName;
        }
        catch
        {
            return null;
        }
    }

    private static string EscapeLogValue(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
