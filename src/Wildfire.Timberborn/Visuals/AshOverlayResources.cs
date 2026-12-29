using System.IO;
using System.Reflection;
using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// Owns one overlay for its entire lifetime. Simulation buffers are borrowed
// for drawing and are never released by the renderer.
internal sealed class AshOverlayResources : IDisposable
{
    private const int AshOverlayTextureSize = 2048;
    private const string AshOverlayTextureResourceName = "Wildfire.Timberborn.Assets.WildfireAshGround2048.png";
    internal const string AshOverlayMaskTextureResourceName = "Wildfire.Timberborn.Assets.WildfireAshMask2048Levels.png";
    internal const string AshOverlayShaderBundleMac = "wildfire_visual_mac";
    private const string AshOverlayShaderBundleWindows = "wildfire_visual_win";
    private const string AshOverlayShaderAssetSuffix = "ashoverlay.shader";
    private const float AshOverlayMaxOpacity = 0.9f;
    private const float AshOverlayLevel1Coverage = 0.30f;
    private const float AshOverlayLevel2Coverage = 0.65f;
    private const float AshOverlayLevel3Coverage = 0.92f;
    private const float AshOverlayCoverageSoftness = 0.065f;
    private const int AshOverlayRenderQueueOffset = -10;
    private static readonly int MainTexturePropertyId = Shader.PropertyToID("_MainTex");
    private static readonly int BaseMapPropertyId = Shader.PropertyToID("_BaseMap");
    private static readonly int AshTexturePropertyId = Shader.PropertyToID("_AshTex");
    private static readonly int MaskTexturePropertyId = Shader.PropertyToID("_MaskTex");
    private static readonly int CompanionFieldsPropertyId = Shader.PropertyToID("_CompanionFields");
    private static readonly int AtmosphericFieldsPropertyId = Shader.PropertyToID("_AtmosphericFields");
    private static readonly int UseCompanionAshPropertyId = Shader.PropertyToID("_UseCompanionAsh");
    private static readonly int UseAtmosphericAshPropertyId = Shader.PropertyToID("_UseAtmosphericAsh");
    private static readonly int GridWidthPropertyId = Shader.PropertyToID("_GridWidth");
    private static readonly int GridHeightPropertyId = Shader.PropertyToID("_GridHeight");
    private static readonly int GridDepthPropertyId = Shader.PropertyToID("_GridDepth");
    private static readonly int MaxOpacityPropertyId = Shader.PropertyToID("_MaxOpacity");
    private static readonly int Level1CoveragePropertyId = Shader.PropertyToID("_Level1Coverage");
    private static readonly int Level2CoveragePropertyId = Shader.PropertyToID("_Level2Coverage");
    private static readonly int Level3CoveragePropertyId = Shader.PropertyToID("_Level3Coverage");
    private static readonly int CoverageSoftnessPropertyId = Shader.PropertyToID("_CoverageSoftness");
    private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");

    private static readonly int MaxVisibleLevelPropertyId = Shader.PropertyToID("_MaxVisibleLevel");

    private readonly ITimberbornFireLogSink _logSink;
    private readonly bool _debugOverlayEnabled;
    private readonly GameObject _root;
    private readonly Mesh _mesh;
    private readonly Material _material;
    private readonly Material _pathMaterial;
    private readonly Texture2D _ashOverlayTexture;
    private readonly Texture2D _ashOverlayMaskTexture;
    private AssetBundle? _shaderBundle;
    private bool _disposed;

    internal AshOverlayResources(ITimberbornFireLogSink logSink, bool debugOverlayEnabled,
        float scale, int maxVisibleLevel)
    {
        _logSink = logSink;
        _debugOverlayEnabled = debugOverlayEnabled;
        try
        {
            Shader? shader = debugOverlayEnabled
                ? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent")
                : LoadAshOverlayShader();
            if (shader is null)
            {
                _logSink.Warning("wildfire_timberborn_gpu_field_renderer_material_unavailable shader=Wildfire/AshOverlay");
                throw new InvalidOperationException("The ash overlay shader was not available for the GPU field renderer.");
            }

            _ashOverlayTexture = CreateTextureFromResource(AshOverlayTextureResourceName, "Wildfire_AshGround2048");
            _ashOverlayMaskTexture = debugOverlayEnabled ? _ashOverlayTexture
                : CreateTextureFromResource(AshOverlayMaskTextureResourceName, "Wildfire_AshMask2048Levels");
            _material = new Material(shader);
            ConfigureGroundMaterial();
            // DirtURP renders at 2998. Native path edges and junctions sit
            // between the ground pass and the char left on existing paths.
            _pathMaterial = new Material(_material);
            _pathMaterial.renderQueue = 2999;
            SetView(scale, maxVisibleLevel);

            _mesh = new Mesh();
            _mesh.name = "Wildfire GPU Field Renderer Mesh";
            _mesh.hideFlags = HideFlags.DontSave;
            _root = new GameObject("Wildfire GPU Field Renderer");
            _root.hideFlags = HideFlags.DontSave;
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { _material, _pathMaterial };
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void SetActive(bool active) => _root.SetActive(active);

    internal void SetView(float scale, int maxVisibleLevel)
    {
        float opacity = Math.Clamp(AshOverlayMaxOpacity * scale, 0f, 1f);
        _material.SetFloat(MaxOpacityPropertyId, opacity);
        _pathMaterial.SetFloat(MaxOpacityPropertyId, opacity);
        _material.SetFloat(MaxVisibleLevelPropertyId, maxVisibleLevel);
        _pathMaterial.SetFloat(MaxVisibleLevelPropertyId, maxVisibleLevel);
    }

    internal void BindFields(TimberbornGpuFieldRendererPresentation field)
    {
        bool useFields = field.HasFields && !_debugOverlayEnabled;
        var companion = useFields ? field.MaterialFieldsBuffer as ComputeBuffer : null;
        var atmosphere = useFields ? field.TransportFieldsBuffer as ComputeBuffer : null;
        Bind(_material);
        Bind(_pathMaterial);

        void Bind(Material material)
        {
            material.SetFloat(UseCompanionAshPropertyId, companion is null ? 0f : 1f);
            material.SetFloat(UseAtmosphericAshPropertyId, atmosphere is null ? 0f : 1f);
            material.SetInt(GridWidthPropertyId, Math.Max(0, field.GridWidth));
            material.SetInt(GridHeightPropertyId, Math.Max(0, field.GridHeight));
            material.SetInt(GridDepthPropertyId, Math.Max(0, field.GridDepth));
            if (companion is not null) material.SetBuffer(CompanionFieldsPropertyId, companion);
            if (atmosphere is not null) material.SetBuffer(AtmosphericFieldsPropertyId, atmosphere);
        }
    }

    internal void Upload(AshOverlayGeometry geometry)
    {
        var mesh = _mesh;
        mesh.Clear();
        if (geometry.Vertices.Length == 0) return;
        mesh.indexFormat = geometry.Vertices.Length > ushort.MaxValue
            ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.vertices = geometry.Vertices;
        mesh.colors = geometry.Colors;
        mesh.uv = geometry.Pattern;
        mesh.uv2 = geometry.Layers;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(geometry.Triangles, 0, geometry.PathStart, 0, false);
        mesh.SetTriangles(geometry.Triangles, geometry.PathStart, geometry.Triangles.Length - geometry.PathStart, 1, false);
        mesh.RecalculateBounds();
    }

    private void ConfigureGroundMaterial()
    {
        _material.name = "Wildfire GPU Field Renderer Material";
        _material.hideFlags = HideFlags.DontSave;
        ConfigureTransparentMaterial(_material);
        _material.SetTexture(MainTexturePropertyId, _ashOverlayTexture);
        _material.SetTexture(BaseMapPropertyId, _ashOverlayTexture);
        _material.SetTexture(AshTexturePropertyId, _ashOverlayTexture);
        _material.SetTexture(MaskTexturePropertyId, _ashOverlayMaskTexture);
        _material.SetFloat(Level1CoveragePropertyId, AshOverlayLevel1Coverage);
        _material.SetFloat(Level2CoveragePropertyId, AshOverlayLevel2Coverage);
        _material.SetFloat(Level3CoveragePropertyId, AshOverlayLevel3Coverage);
        _material.SetFloat(CoverageSoftnessPropertyId, AshOverlayCoverageSoftness);
        _material.SetColor(ColorPropertyId, Color.white);
        _material.SetColor(BaseColorPropertyId, Color.white);
        _material.renderQueue = _debugOverlayEnabled
            ? (int)UnityEngine.Rendering.RenderQueue.Transparent + 500
            : (int)UnityEngine.Rendering.RenderQueue.Transparent + AshOverlayRenderQueueOffset;
    }

    private static void ConfigureTransparentMaterial(Material material)
    {
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
        material.EnableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        if (material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface", 1f);
        }
    }

    private static Texture2D CreateTextureFromResource(
        string resourceName,
        string textureName)
    {
        using Stream stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream(resourceName) ??
            throw new InvalidOperationException(
                $"Embedded ash overlay texture resource was not found: {resourceName}");
        using MemoryStream memoryStream = new();
        stream.CopyTo(memoryStream);
        var texture = new Texture2D(AshOverlayTextureSize, AshOverlayTextureSize, TextureFormat.RGBA32, mipChain: true);
        try
        {
            if (!texture.LoadImage(memoryStream.ToArray(), markNonReadable: false))
                throw new InvalidOperationException("Unity could not decode the embedded Wildfire ash overlay texture.");

            texture.name = textureName;
            texture.filterMode = FilterMode.Trilinear;
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.hideFlags = HideFlags.DontSave;
            return texture;
        }
        catch
        {
            UnityEngine.Object.Destroy(texture);
            throw;
        }
    }

    private Shader? LoadAshOverlayShader()
    {
        Shader? loaded = Shader.Find("Wildfire/AshOverlay");
        if (loaded is not null)
        {
            return loaded;
        }

        string bundleName = Application.platform switch
        {
            RuntimePlatform.OSXEditor or RuntimePlatform.OSXPlayer => AshOverlayShaderBundleMac,
            RuntimePlatform.WindowsEditor or RuntimePlatform.WindowsPlayer => AshOverlayShaderBundleWindows,
            _ => throw new PlatformNotSupportedException(
                $"Wildfire ash overlay AssetBundle is not packaged for Unity platform {Application.platform}."),
        };
        string bundlePath = WildfireBundles.Resolve(bundleName);
        if (!File.Exists(bundlePath))
        {
            _logSink.Warning(
                $"wildfire_timberborn_ash_overlay_shader_missing bundle={bundleName} path=\"{EscapeLogValue(bundlePath)}\"");
            return null;
        }

        _shaderBundle = WildfireAssetBundles.Load(bundlePath);
        if (_shaderBundle is null)
        {
            _logSink.Warning(
                $"wildfire_timberborn_ash_overlay_shader_load_failed bundle={bundleName} reason=null_bundle");
            return null;
        }

        string[] assetNames = _shaderBundle.GetAllAssetNames();
        string? shaderAssetName = assetNames.FirstOrDefault(name =>
            name.EndsWith(AshOverlayShaderAssetSuffix, StringComparison.OrdinalIgnoreCase));
        if (shaderAssetName is null)
        {
            _logSink.Warning(
                $"wildfire_timberborn_ash_overlay_shader_missing_asset bundle={bundleName} assets={string.Join(",", assetNames)}");
            return null;
        }

        Shader? shader = _shaderBundle.LoadAsset<Shader>(shaderAssetName);
        if (shader is null)
        {
            _logSink.Warning(
                $"wildfire_timberborn_ash_overlay_shader_load_failed bundle={bundleName} asset={shaderAssetName} reason=null_shader");
            return null;
        }

        _logSink.Info(
            $"wildfire_timberborn_ash_overlay_shader_loaded bundle={bundleName} asset={shaderAssetName}");
        return shader;
    }
    private static string EscapeLogValue(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DestroyUnityObject(_root);
        DestroyUnityObject(_mesh);
        DestroyUnityObject(_material);
        DestroyUnityObject(_pathMaterial);
        DestroyUnityObject(_ashOverlayTexture);
        if (!ReferenceEquals(_ashOverlayTexture, _ashOverlayMaskTexture))
            DestroyUnityObject(_ashOverlayMaskTexture);
        UnloadShaderBundle();
    }

    private void DestroyUnityObject(UnityEngine.Object? target)
    {
        if (target is null)
        {
            return;
        }

        try
        {
            UnityEngine.Object.Destroy(target);
        }
        catch (NullReferenceException)
        {
            LogClearSkipped();
        }
        catch (MissingReferenceException)
        {
            LogClearSkipped();
        }
    }

    private void UnloadShaderBundle()
    {
        AssetBundle? bundle = _shaderBundle;
        _shaderBundle = null;
        if (bundle is null)
        {
            return;
        }

        try
        {
            bundle.Unload(unloadAllLoadedObjects: true);
        }
        catch (NullReferenceException)
        {
            LogClearSkipped();
        }
        catch (MissingReferenceException)
        {
            LogClearSkipped();
        }
    }

    private void LogClearSkipped()
    {
        _logSink.Warning(
            "wildfire_timberborn_gpu_field_renderer_clear_skipped " +
            "reason=unity_teardown");
    }
}
