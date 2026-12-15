using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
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
            $"preset={TimberbornQaCommandBridge.FormatToken(preset.Name)} " +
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

public sealed class TimberbornComputeShaderLoader : IDisposable
{
    public const string MacBundleName = "wildfire_compute_mac";
    public const string WindowsBundleName = "wildfire_compute_win";
    public const string MacDiagnosticBundleName = "wildfire_diagnostic_mac";
    public const string WindowsDiagnosticBundleName = "wildfire_diagnostic_win";
    public const string PrivateBundleDirectoryName = "ComputeShaders";

    private readonly ITimberbornFireLogSink _logSink;
    private AssetBundle? _assetBundle;
    private ComputeShader? _shader;
    private bool _ownsAssetBundle;

    public TimberbornComputeShaderLoader(ITimberbornFireLogSink logSink)
    {
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
    }

    public ComputeShader Load()
    {
        if (_shader != null)
        {
            return _shader;
        }

        string bundleName = GetPlatformBundleName();
        string bundlePath = GetBundlePath(bundleName);
        _logSink.Info($"wildfire_timberborn_compute_asset_load_started bundle={bundleName} path=\"{bundlePath}\"");
        _logSink.Info(
            $"wildfire_timberborn_compute_asset_context unity_version=\"{Application.unityVersion}\" platform={Application.platform} supports_compute_shaders={SystemInfo.supportsComputeShaders}");
        ProbeDiagnosticTextBundle();

        if (!File.Exists(bundlePath))
        {
            throw new FileNotFoundException("Wildfire compute shader AssetBundle was not deployed.", bundlePath);
        }

        try
        {
            _assetBundle = TryFindLoadedComputeBundle(bundleName);
            if (_assetBundle != null)
            {
                _ownsAssetBundle = false;
                _logSink.Info(
                    $"wildfire_timberborn_compute_asset_reused bundle={bundleName} loaded_bundle=\"{_assetBundle.name}\"");
            }
            else
            {
                _assetBundle = WildfireAssetBundles.Load(bundlePath);
                _ownsAssetBundle = _assetBundle != null;
            }

            if (_assetBundle == null)
            {
                throw new InvalidOperationException($"Unity could not load the Wildfire compute shader AssetBundle at '{bundlePath}'.");
            }

            string[] assetNames = _assetBundle.GetAllAssetNames();
            string? shaderAssetName = FindFireSimAssetName(assetNames);
            if (shaderAssetName is null)
            {
                throw new InvalidOperationException(
                    $"Wildfire compute shader AssetBundle '{bundlePath}' did not contain FireSim.compute. Assets: {string.Join(",", assetNames)}");
            }

            _shader = _assetBundle.LoadAsset<ComputeShader>(shaderAssetName);
            if (_shader == null)
            {
                throw new InvalidOperationException(
                    $"Wildfire compute shader asset '{shaderAssetName}' was present but did not load as a ComputeShader.");
            }

            _shader.FindKernel(TimberbornComputeFireSimulator.ApplyExternalChangesKernelName);
            _shader.FindKernel(TimberbornComputeFireSimulator.FullGridKernelName);
            _logSink.Info(
                $"wildfire_timberborn_compute_asset_loaded bundle={bundleName} asset={shaderAssetName}");
            return _shader;
        }
        catch
        {
            UnloadOwnedAssetBundle();
            throw;
        }
    }

    public void Dispose()
    {
        UnloadOwnedAssetBundle();
    }

    public static TimberbornComputeShaderBundleProbe ProbeDeployedBundles()
    {
        string computeBundleName = GetPlatformBundleName();
        string diagnosticBundleName = GetPlatformDiagnosticBundleName();
        string computeBundlePath = GetBundlePath(computeBundleName);
        string diagnosticBundlePath = GetBundlePath(diagnosticBundleName);
        TimberbornAssetBundleFileProbe computeProbe = ProbeAssetBundleFile(computeBundlePath);
        TimberbornAssetBundleFileProbe diagnosticProbe = ProbeAssetBundleFile(diagnosticBundlePath);

        return new TimberbornComputeShaderBundleProbe(
            computeBundleName,
            computeBundlePath,
            computeProbe.Exists,
            computeProbe.SizeBytes,
            computeProbe.Header,
            computeProbe.ReadError,
            diagnosticBundleName,
            diagnosticBundlePath,
            diagnosticProbe.Exists,
            diagnosticProbe.SizeBytes,
            diagnosticProbe.Header,
            diagnosticProbe.ReadError);
    }

    private static TimberbornAssetBundleFileProbe ProbeAssetBundleFile(string path)
    {
        if (!File.Exists(path))
        {
            return new TimberbornAssetBundleFileProbe(
                Exists: false,
                SizeBytes: null,
                Header: null,
                ReadError: null);
        }

        try
        {
            FileInfo fileInfo = new(path);
            byte[] headerBytes = new byte[16];
            using FileStream stream = File.OpenRead(path);
            int bytesRead = stream.Read(headerBytes, 0, headerBytes.Length);
            string header = Encoding.ASCII.GetString(headerBytes, 0, bytesRead).TrimEnd('\0');

            return new TimberbornAssetBundleFileProbe(
                Exists: true,
                SizeBytes: fileInfo.Length,
                Header: header,
                ReadError: null);
        }
        catch (Exception exception)
        {
            return new TimberbornAssetBundleFileProbe(
                Exists: true,
                SizeBytes: null,
                Header: null,
                ReadError: exception.Message);
        }
    }

    private AssetBundle? TryFindLoadedComputeBundle(string bundleName)
    {
        AssetBundle[] loadedBundles = AssetBundle.GetAllLoadedAssetBundles().ToArray();
        _logSink.Info($"wildfire_timberborn_compute_asset_loaded_bundle_scan count={loadedBundles.Length}");

        foreach (AssetBundle loadedBundle in loadedBundles)
        {
            string[] assetNames = loadedBundle.GetAllAssetNames();
            string? shaderAssetName = FindFireSimAssetName(assetNames);
            if (shaderAssetName != null)
            {
                _logSink.Info(
                    $"wildfire_timberborn_compute_asset_loaded_bundle_match bundle={bundleName} loaded_bundle=\"{loadedBundle.name}\" asset={shaderAssetName}");
                return loadedBundle;
            }

            if (string.Equals(loadedBundle.name, bundleName, StringComparison.OrdinalIgnoreCase))
            {
                _logSink.Info(
                    $"wildfire_timberborn_compute_asset_loaded_bundle_name_conflict bundle={bundleName} assets={string.Join(",", assetNames)}");
            }
        }

        return null;
    }

    private void ProbeDiagnosticTextBundle()
    {
        string bundleName = GetPlatformDiagnosticBundleName();
        string bundlePath = GetBundlePath(bundleName);
        _logSink.Info($"wildfire_timberborn_diagnostic_asset_load_started bundle={bundleName} path=\"{bundlePath}\"");

        if (!File.Exists(bundlePath))
        {
            _logSink.Warning($"wildfire_timberborn_diagnostic_asset_missing bundle={bundleName} path=\"{bundlePath}\"");
            return;
        }

        AssetBundle? diagnosticBundle = null;
        try
        {
            diagnosticBundle = WildfireAssetBundles.Load(bundlePath);
            if (diagnosticBundle == null)
            {
                _logSink.Warning($"wildfire_timberborn_diagnostic_asset_load_failed bundle={bundleName} reason=null_bundle");
                return;
            }

            string[] assetNames = diagnosticBundle.GetAllAssetNames();
            string? diagnosticAssetName = FindDiagnosticAssetName(assetNames);
            if (diagnosticAssetName is null)
            {
                _logSink.Warning(
                    $"wildfire_timberborn_diagnostic_asset_missing_text bundle={bundleName} assets={string.Join(",", assetNames)}");
                return;
            }

            TextAsset? diagnosticAsset = diagnosticBundle.LoadAsset<TextAsset>(diagnosticAssetName);
            if (diagnosticAsset == null)
            {
                _logSink.Warning(
                    $"wildfire_timberborn_diagnostic_asset_load_failed bundle={bundleName} asset={diagnosticAssetName} reason=null_text_asset");
                return;
            }

            _logSink.Info(
                $"wildfire_timberborn_diagnostic_asset_loaded bundle={bundleName} asset={diagnosticAssetName} text_length={diagnosticAsset.text.Length}");
        }
        catch (Exception exception)
        {
            _logSink.Warning(
                $"wildfire_timberborn_diagnostic_asset_load_failed bundle={bundleName} message=\"{EscapeLogValue(exception.Message)}\"");
        }
        finally
        {
            diagnosticBundle?.Unload(unloadAllLoadedObjects: true);
        }
    }

    private void UnloadOwnedAssetBundle()
    {
        if (_assetBundle != null && _ownsAssetBundle)
        {
            _assetBundle.Unload(unloadAllLoadedObjects: true);
        }

        _assetBundle = null;
        _shader = null;
        _ownsAssetBundle = false;
    }

    private static string? FindFireSimAssetName(IEnumerable<string> assetNames)
    {
        return assetNames.FirstOrDefault(static name =>
            name.EndsWith("firesim.compute", StringComparison.OrdinalIgnoreCase));
    }

    private static string? FindDiagnosticAssetName(IEnumerable<string> assetNames)
    {
        return assetNames.FirstOrDefault(static name =>
            name.EndsWith("diagnostic.txt", StringComparison.OrdinalIgnoreCase));
    }

    private static string GetPlatformBundleName()
    {
        return Application.platform switch
        {
            RuntimePlatform.OSXEditor or RuntimePlatform.OSXPlayer => MacBundleName,
            RuntimePlatform.WindowsEditor or RuntimePlatform.WindowsPlayer => WindowsBundleName,
            _ => throw new PlatformNotSupportedException(
                $"Wildfire compute AssetBundle is not packaged for Unity platform {Application.platform}."),
        };
    }

    private static string GetPlatformDiagnosticBundleName()
    {
        return Application.platform switch
        {
            RuntimePlatform.OSXEditor or RuntimePlatform.OSXPlayer => MacDiagnosticBundleName,
            RuntimePlatform.WindowsEditor or RuntimePlatform.WindowsPlayer => WindowsDiagnosticBundleName,
            _ => throw new PlatformNotSupportedException(
                $"Wildfire diagnostic AssetBundle is not packaged for Unity platform {Application.platform}."),
        };
    }

    private static string EscapeLogValue(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    private static string GetBundlePath(string bundleName)
    {
        string[] candidatePaths = GetCandidateModDirectories()
            .Select(directory => Path.Combine(directory, PrivateBundleDirectoryName, bundleName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        string? existingPath = candidatePaths.FirstOrDefault(File.Exists);
        if (existingPath != null)
        {
            return existingPath;
        }

        return candidatePaths.FirstOrDefault() ??
            throw new InvalidOperationException("Could not resolve a Wildfire compute shader AssetBundle path.");
    }

    private static IEnumerable<string> GetCandidateModDirectories()
    {
        string? assemblyDirectory = TryGetDirectoryName(typeof(WildfireConfigurator).Assembly.Location);
        string? assemblyModDirectory = TryGetParentDirectory(assemblyDirectory);
        if (assemblyModDirectory != null)
        {
            yield return assemblyModDirectory;
        }

        string? homeDirectory = Environment.GetEnvironmentVariable("HOME");
        if (!string.IsNullOrWhiteSpace(homeDirectory))
        {
            yield return Path.Combine(homeDirectory, "Documents", "Timberborn", "Mods", "Wildfire");
        }

        string documentsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrWhiteSpace(documentsDirectory))
        {
            yield return Path.Combine(documentsDirectory, "Timberborn", "Mods", "Wildfire");
        }
    }

    private static string? TryGetDirectoryName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            string resolvedPath = Path.IsPathRooted(path) ? path : Path.GetFullPath(path);
            string? directory = Path.GetDirectoryName(resolvedPath);
            return string.IsNullOrWhiteSpace(directory) ? null : directory;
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
}

public sealed record TimberbornComputeShaderBundleProbe(
    string ComputeBundleName,
    string ComputeBundlePath,
    bool ComputeBundleExists,
    long? ComputeBundleSizeBytes,
    string? ComputeBundleHeader,
    string? ComputeBundleReadError,
    string DiagnosticBundleName,
    string DiagnosticBundlePath,
    bool DiagnosticBundleExists,
    long? DiagnosticBundleSizeBytes,
    string? DiagnosticBundleHeader,
    string? DiagnosticBundleReadError);

public sealed record TimberbornAssetBundleFileProbe(
    bool Exists,
    long? SizeBytes,
    string? Header,
    string? ReadError);

public interface ITimberbornConfigurableFireSimParameters
{
    void UpdateParameters(FireSimParameters parameters);
}

public sealed partial class TimberbornComputeFireSimulator :
    IFireSimAshCollectionSimulator, IFireSimAshApplicationSimulator, IFireSimAshWashoutSimulator,
    ITimberbornGpuVisualFieldStateProvider,
    ITimberbornConfigurableFireSimParameters,
    ITimberbornFireSimPersistenceState,
    ITimberbornTransportFieldReader, ITimberbornCellFieldReader,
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
    private readonly int _fullGridKernel;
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
        : this(grid, initialCells, shader, logSink, visualFieldSurface, parameters, materialFields, windProvider, null)
    {
    }

    private TimberbornComputeFireSimulator(
        FireGrid grid, ReadOnlySpan<ushort> initialCells, ComputeShader shader, ITimberbornFireLogSink logSink,
        ITimberbornGpuVisualFieldSurface visualFieldSurface, FireSimParameters parameters,
        ReadOnlySpan<WildfireMaterialField> materialFields, ITimberbornWindProvider windProvider, FireSimSnapshot? restored)
    {
        if (grid.CellCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(grid), grid, "Fire grid dimensions must produce at least one cell.");
        }

        if (initialCells.Length != grid.CellCount)
        {
            throw new ArgumentException(
                $"Initial cell count {initialCells.Length} must match grid cell count {grid.CellCount}.",
                nameof(initialCells));
        }

        if (!materialFields.IsEmpty && materialFields.Length != grid.CellCount)
        {
            throw new ArgumentException(
                $"Material field count {materialFields.Length} must match grid cell count {grid.CellCount}.",
                nameof(materialFields));
        }

        _shader = shader ?? throw new ArgumentNullException(nameof(shader));
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        _visualFieldSurface = visualFieldSurface ?? throw new ArgumentNullException(nameof(visualFieldSurface));
        _parameters = parameters;
        _windProvider = windProvider ?? throw new ArgumentNullException(nameof(windProvider));
        Grid = grid;
        WildfireMaterialField[] materialValues = materialFields.IsEmpty
            ? Enumerable.Repeat(WildfireMaterialField.Empty, grid.CellCount).ToArray()
            : materialFields.ToArray();
        FireSimMaterialIdentity[] initialMaterial = materialValues.Select((field, cell) =>
            new FireSimMaterialIdentity(field.TargetId, restored?.SlotIds[cell] ?? (field.TargetId == 0 ? 0u : checked((uint)cell + 1)))).ToArray();
        _step = restored is null ? new FireSimStepCoordinator(grid.CellCount, grid.CellCount, initialMaterial) : new FireSimStepCoordinator(restored, grid.CellCount);
        _seed = restored?.Seed ?? 0;
        _applyExternalChangesKernel = _shader.FindKernel(ApplyExternalChangesKernelName);
        _fullGridKernel = _shader.FindKernel(FullGridKernelName);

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

            uint[] packedCells = initialCells.ToArray().Select(static cell => (uint)cell).ToArray();
            _materialHandoff = new TimberbornMaterialHandoffBuffers(initialMaterial);
            _currentCells.SetData(packedCells);
            _nextCells.SetData(packedCells);
            _currentTransportFields.SetData(restored?.TransportFields ?? new uint[grid.CellCount]);
            _nextTransportFields.SetData(restored?.TransportFields ?? new uint[grid.CellCount]);
            _materialTargetIds.SetData(materialValues.Select(static field => field.TargetId).ToArray());
            _materialFields.SetData(materialValues.Select(static field => field.State.Pack()).ToArray());
            if (restored is not null) _visualFields.SetData(CreateRestoredVisualFields(packedCells, restored.TransportFields, parameters));
            _readCells = _currentCells;
            _writeCells = _nextCells;
            _readTransportFields = _currentTransportFields;
            _writeTransportFields = _nextTransportFields;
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
            _visualFields.SetData(CreateRestoredVisualFields(cells, transportFields, _parameters));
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

    private static Vector4[] CreateRestoredVisualFields(
        IReadOnlyList<uint> cells,
        IReadOnlyList<uint> transportFields,
        FireSimParameters parameters)
    {
        return Enumerable.Range(0, cells.Count)
            .Select(index => CreateRestoredVisualField(
                checked((ushort)(cells[index] & 0xFFFFu)),
                index < transportFields.Count
                    ? WildfireTransportFieldState.Unpack(transportFields[index])
                    : WildfireTransportFieldState.Empty,
                parameters))
            .ToArray();
    }

    private static Vector4 CreateRestoredVisualField(
        ushort cell,
        WildfireTransportFieldState atmospheric,
        FireSimParameters parameters)
    {
        float fuel = PackedCell.Fuel(cell) / 15f;
        float heat = PackedCell.Heat(cell) / 15f;
        bool terrain = PackedCell.Terrain(cell) == 1;
        bool burning = PackedCell.BurningLevel(cell) > 0;
        bool ashCandidate = terrain && PackedCell.Fuel(cell) <= 2 && PackedCell.Heat(cell) > 0;

        float fire = burning
            ? Saturate(parameters.VisualFireBaseIntensity + (heat * parameters.VisualFireHeatWeight))
            : 0f;
        float smoke = atmospheric.Smoke / 7f;
        float ash = atmospheric.Ash / 7f;
        // BuildVisualSample includes hot fuel in visibility even when the
        // transported smoke channel has already moved to another cell.
        float localSmoke = terrain && fuel > 0f && heat > 0f
            ? Saturate(parameters.VisualSmokeBaseIntensity + (heat * parameters.VisualSmokeHeatWeight))
            : 0f;
        float cellAsh = ashCandidate
            ? Saturate(parameters.AshPresentationBaseIntensity + ((1f - fuel) * parameters.AshPresentationFuelWeight) + (heat * parameters.AshPresentationHeatWeight))
            : 0f;
        float cellVisibility = MathF.Max(
            heat * parameters.VisualVisibilityHeatWeight,
            MathF.Max(fire, MathF.Max(localSmoke * parameters.VisualVisibilitySmokeWeight,
                cellAsh * parameters.AshPresentationVisibilityWeight)));
        float visibility = MathF.Max(
            cellVisibility,
            MathF.Max(smoke * parameters.VisualVisibilitySmokeWeight, ash * parameters.AshPresentationVisibilityWeight));

        return new Vector4(fire, smoke, ash, visibility);
    }

    private static float Saturate(float value)
    {
        return Math.Clamp(value, 0f, 1f);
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
        DispatchKernel(_applyExternalChangesKernel, ApplyExternalChangesKernelName, dispatchTick, changes.Length, 1, 1, 1);
    }

    void IFireSimStepBackend.Simulate(uint dispatchTick)
    {
        _step.InvalidateSettledField();
        BindKernel(_fullGridKernel, dispatchTick, 0u);
        int groupsX = GetThreadGroups(Width, ThreadGroupSizeX);
        int groupsY = GetThreadGroups(Height, ThreadGroupSizeY);
        int groupsZ = GetThreadGroups(Depth, ThreadGroupSizeZ);
        DispatchKernel(_fullGridKernel, FullGridKernelName, dispatchTick, 0, groupsX, groupsY, groupsZ);
    }

    CellDelta[] IFireSimStepBackend.ReadDeltas(uint dispatchTick)
    {
        _logSink.StepInfo($"wildfire_timberborn_gpu_readback_started tick={dispatchTick}");
        Stopwatch readbackStopwatch = Stopwatch.StartNew();
        CellDelta[] deltas = ReadDeltas();
        readbackStopwatch.Stop();
        _logSink.StepInfo(
            $"wildfire_timberborn_gpu_readback_completed tick={dispatchTick} delta_count={deltas.Length} elapsed_ms={readbackStopwatch.Elapsed.TotalMilliseconds:F3}");
        return deltas;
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
        Stopwatch stopwatch = Stopwatch.StartNew();
        _logSink.StepInfo(
            $"wildfire_timberborn_gpu_dispatch_kernel_started kernel={kernelName} tick={tick} groups={groupsX}x{groupsY}x{groupsZ} change_count={changeCount}");
        _shader.Dispatch(kernel, groupsX, groupsY, groupsZ);
        stopwatch.Stop();
        _logSink.StepInfo(
            $"wildfire_timberborn_gpu_dispatch_kernel_completed kernel={kernelName} tick={tick} elapsed_ms={stopwatch.Elapsed.TotalMilliseconds:F3}");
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

    private CellDelta[] ReadDeltas()
    {
        uint[] counter = new uint[1];
        ComputeBuffer.CopyCount(_deltas, _deltaCounter, 0);
        _deltaCounter.GetData(counter);
        uint rawDeltaCount = counter[0];

        if (rawDeltaCount > _deltas.count)
        {
            throw new InvalidOperationException(
                $"GPU delta counter returned {rawDeltaCount}, but buffer capacity is {_deltas.count}.");
        }

        int deltaCount = checked((int)rawDeltaCount);
        _logSink.StepInfo($"wildfire_timberborn_gpu_readback_counter tick={_step.CurrentTick} delta_count={deltaCount}");
        if (deltaCount == 0)
        {
            return Array.Empty<CellDelta>();
        }

        GpuCellDelta[] rawDeltas = new GpuCellDelta[deltaCount];
        _deltas.GetData(rawDeltas, 0, 0, deltaCount);
        return rawDeltas
            .Select(static delta => new CellDelta(
                checked((int)delta.Index),
                checked((ushort)(delta.OldCell & 0xFFFFu)),
                checked((ushort)(delta.NewCell & 0xFFFFu)), delta.TargetId, delta.SlotId))
            .ToArray();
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

    [StructLayout(LayoutKind.Sequential)]
    private struct GpuCellDelta
    {
        public uint Index;
        public uint OldCell;
        public uint NewCell;
        public uint TargetId;
        public uint SlotId;
    }

}
