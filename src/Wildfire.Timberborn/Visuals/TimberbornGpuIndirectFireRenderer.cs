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
// Smoke:  staggered billboard quads per visible cell, alpha blended.
// Steam:  rising billboard quads per visible cell, alpha blended.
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
    private bool           _faded;
    private float          _appliedVisualIntensity = -1f;
    private TimberbornCloudComposite? _cloudComposite;
    private readonly FireVisualActivity _activity = new();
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

    internal void SetVisualIntensityScale(float scale, bool faded)
    {
        if (!_initialized || (scale == _appliedVisualIntensity && faded == _faded)) return;
        // Flames are additive. Keep a visible warning without washing out
        // the building or volunteer the player is trying to inspect.
        _faded = faded;
        _flameMaterial!.SetFloat("_VisualIntensity", faded ? .42f * scale : scale);
        if (scale == _appliedVisualIntensity) return;
        _smokeMaterial!.SetFloat("_MaxOpacity", FireEffectTuning.SmokeOpacity(scale));
        _steamMaterial!.SetFloat("_MaxOpacity", FireEffectTuning.SteamOpacity(scale));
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
            FireEffectTuning.Log(_logSink);
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                "wildfire_timberborn_gpu_indirect_renderer_init_failed " +
                $"message=\"{EscapeLogValue(exception.Message)}\"");
            DisposeGpuResources();
        }
    }

    private KindlingPlume? _kindling;
    internal void DrawKindling(KindlingPresentation cues, int maxLevel)
    {
        if (!_initialized) return;
        float scale = _appliedVisualIntensity > 0 ? _appliedVisualIntensity : _options.VisualIntensityScale;
        (_kindling ??= new()).Draw(cues, _grid, maxLevel, _windProvider.CurrentWind.Normalized(), _faded ? scale * .2f : scale);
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
        var smoothing = _activity.SmoothingDelta(_simulator.VisualFieldSurfaceState.LastUpdatedTick,
            _simulator.HasStationaryField(), _flashes.Count > 0, Time.deltaTime);
        if (smoothing is not float elapsed)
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
        _cloudComposite!.Update(_appliedVisualIntensity > 0 ? _appliedVisualIntensity : _options.VisualIntensityScale, _faded);
    }

    public void SeedSmoothedFieldsFromRestoredBuffers(uint tick)
    {
        if (!_initialized)
        {
            return;
        }

        bool hasEffects = SeedSmoothedFields(_grid.CellCount, _simulator.VisualFieldsBuffer.GetData,
            _simulator.CurrentAtmosphericFieldsBuffer.GetData, _smoothedFieldsBuffer!.SetData);
        _activity.Restore(tick, hasEffects);
        _logSink.Info(
            "wildfire_timberborn_gpu_indirect_renderer_seeded " +
            $"tick={tick} " +
            $"cell_count={_grid.CellCount}");
    }

    internal static bool SeedSmoothedFields(int count, Action<Vector4[]> readVisual,
        Action<uint[]> readAtmosphere, Action<Vector4[]> upload)
    {
        var fields = new Vector4[count];
        var atmosphere = new uint[count];
        readVisual(fields);
        readAtmosphere(atmosphere);

        // The two layouts share fire and smoke. Reuse the readback, replacing ash
        // and visibility with the contamination and steam consumed by SmoothFields.
        bool hasEffects = false;
        for (int i = 0; i < count; i++)
        {
            var air = WildfireTransportFieldState.Unpack(atmosphere[i]);
            // Smoke starts at the visual value and moves toward the atmospheric
            // value. Either can make a plume, including above the current cutaway.
            hasEffects |= fields[i].x != 0 || fields[i].y != 0 || air.Smoke != 0 || air.Steam != 0;
            fields[i].z = air.SmokeContamination / 7f;
            fields[i].w = air.Steam / 7f;
        }
        upload(fields);
        return hasEffects;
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

        string bundlePath = WildfireBundles.Resolve(bundleName);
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
            FireEffectTuning.CloudVerticesPerCell,
            0u,
            0u,
            0u,
        });
        _smokeArgsBuffer.name = "wildfire.smoke_indirect_args";

        _steamArgsBuffer = new ComputeBuffer(4, sizeof(uint), ComputeBufferType.IndirectArguments);
        _steamArgsBuffer.SetData(new uint[]
        {
            FireEffectTuning.CloudVerticesPerCell,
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
        FireEffectTuning.BindSmoke(_options.VisualIntensityScale, _smokeMaterial.SetFloat, _smokeMaterial.SetColor);

        _steamMaterial = new Material(cloudShader) { name = "wildfire_steam" };
        _steamMaterial.SetTexture("_NoiseTexture", _cloudNoise);
        _steamMaterial.SetBuffer("_VisibleCells", _visibleSteamCells!);
        _steamMaterial.SetBuffer("_SmoothedFields",     _smoothedFieldsBuffer!);
        _steamMaterial.SetBuffer("_CellWorldPositions", _cellPositionsBuffer!);
        FireEffectTuning.BindSteam(_options.VisualIntensityScale, _steamMaterial.SetFloat, _steamMaterial.SetColor);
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
        FireEffectTuning.BindSmoothing(_smoothingShader.SetFloat);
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
        _kindling?.Dispose();
        _kindling = null;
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
    private static string EscapeLogValue(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
