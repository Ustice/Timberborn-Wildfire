using System.Text;
using UnityEngine;

namespace Wildfire.Timberborn.Simulation;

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
        string bundlePath = WildfireBundles.Resolve(bundleName);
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
        string computeBundlePath = WildfireBundles.Resolve(computeBundleName);
        string diagnosticBundlePath = WildfireBundles.Resolve(diagnosticBundleName);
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
        string bundlePath = WildfireBundles.Resolve(bundleName);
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
