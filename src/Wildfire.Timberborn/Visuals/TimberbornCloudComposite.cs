using UnityEngine;
using UnityEngine.Rendering;

namespace Wildfire.Timberborn.Visuals;

// Cloud overdraw scales with the cloud image, independently of the game's resolution.
// A separate composite bounds accumulated opacity so the colony remains readable.
internal sealed class TimberbornCloudComposite : IDisposable
{
    private static readonly int CloudImage = Shader.PropertyToID("_WildfireCloudImage");
    private readonly Material _smoke;
    private readonly Material _steam;
    private readonly ComputeBuffer _smokeArgs;
    private readonly ComputeBuffer _steamArgs;
    private readonly ITimberbornFireLogSink _log;
    private Camera? _camera;
    private CommandBuffer? _commands;
    private int _width;
    private int _height;

    public TimberbornCloudComposite(Material smoke, Material steam,
        ComputeBuffer smokeArgs, ComputeBuffer steamArgs, ITimberbornFireLogSink log)
    {
        _smoke = smoke;
        _steam = steam;
        _smokeArgs = smokeArgs;
        _steamArgs = steamArgs;
        _log = log;
        RenderPipelineManager.endCameraRendering += Render;
    }

    public void Update(float intensity)
    {
        _smoke.SetFloat("_OpacityLimit", Mathf.Clamp01(.78f * intensity));
        Camera camera = Camera.main;
        if (camera == null) return;
        int width = Math.Max(1, camera.pixelWidth / 2);
        int height = Math.Max(1, camera.pixelHeight / 2);
        if (camera == _camera && width == _width && height == _height) return;

        Detach();
        _camera = camera;
        _width = width;
        _height = height;
        // Other effects may also need depth; do not remove their request on disposal.
        camera.depthTextureMode |= DepthTextureMode.Depth;
        var commands = new CommandBuffer { name = "Wildfire clouds" };
        commands.GetTemporaryRT(CloudImage, width, height, 0, FilterMode.Bilinear,
            RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
        commands.SetRenderTarget(CloudImage);
        commands.ClearRenderTarget(false, true, Color.clear);
        commands.DrawProceduralIndirect(Matrix4x4.identity, _smoke, 0,
            MeshTopology.Triangles, _smokeArgs);
        commands.DrawProceduralIndirect(Matrix4x4.identity, _steam, 0,
            MeshTopology.Triangles, _steamArgs);
        commands.Blit(CloudImage, BuiltinRenderTextureType.CameraTarget, _smoke, 1);
        commands.ReleaseTemporaryRT(CloudImage);
        _commands = commands;
        _log.Info($"wildfire_cloud_composite camera={camera.name} width={width} height={height}");
    }

    private void Render(ScriptableRenderContext context, Camera camera)
    {
        if (camera != _camera || _commands == null) return;
        // URP's final blit changes render state. Restore this camera's view before
        // drawing world-space clouds, then submit the additional camera work.
        context.SetupCameraProperties(camera);
        context.ExecuteCommandBuffer(_commands);
        context.Submit();
    }

    public void Dispose()
    {
        RenderPipelineManager.endCameraRendering -= Render;
        Detach();
    }

    private void Detach()
    {
        if (_commands == null) return;
        _commands.Dispose();
        _commands = null;
        _camera = null;
    }
}
