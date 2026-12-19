using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace Wildfire.Timberborn.Visuals;

// Cloud overdraw scales with the cloud image, independently of the game's resolution.
// URP owns the image lifetime and schedules the composite before postprocessing/UI.
internal sealed class TimberbornCloudComposite : ScriptableRenderPass, IDisposable
{
    private static readonly int DepthTexture = Shader.PropertyToID("_CameraDepthTexture");
    private readonly Material _smoke;
    private readonly Material _steam;
    private readonly ComputeBuffer _smokeArgs;
    private readonly ComputeBuffer _steamArgs;
    private readonly ITimberbornFireLogSink _log;
    private Camera? _camera;
    private bool _fadeSmoke;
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
        renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
        ConfigureInput(ScriptableRenderPassInput.Depth);
        RenderPipelineManager.beginCameraRendering += Enqueue;
    }

    internal void Suspend() => _camera = null;

    public void Update(float intensity, bool fadeSmoke)
    {
        _fadeSmoke = fadeSmoke;
        float limit = Mathf.Clamp01(.78f * intensity);
        _smoke.SetFloat("_OpacityLimit", fadeSmoke ? limit * .23f : limit);
        if (fadeSmoke) _steam.SetFloat("_OpacityLimit", limit);
        _camera = Camera.main;
    }

    private void Enqueue(ScriptableRenderContext context, Camera camera)
    {
        if (camera == _camera)
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
    }

    public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
    {
        var resources = frameData.Get<UniversalResourceData>();
        var cameraData = frameData.Get<UniversalCameraData>();
        RenderTextureDescriptor descriptor = cameraData.cameraTargetDescriptor;
        descriptor.width = Math.Max(1, descriptor.width / 2);
        descriptor.height = Math.Max(1, descriptor.height / 2);
        descriptor.depthBufferBits = 0;
        descriptor.msaaSamples = 1;
        descriptor.colorFormat = RenderTextureFormat.ARGBHalf;
        TextureHandle clouds = UniversalRenderer.CreateRenderGraphTexture(graph, descriptor,
            "Wildfire clouds", false, FilterMode.Bilinear);

        using var builder = graph.AddUnsafePass<PassData>("Wildfire clouds", out var data);
        data.Owner = this;
        data.Clouds = clouds;
        data.Color = resources.activeColorTexture;
        data.Depth = resources.cameraDepthTexture;
        builder.UseTexture(data.Clouds, AccessFlags.Write);
        builder.UseTexture(data.Color, AccessFlags.ReadWrite);
        builder.UseTexture(data.Depth, AccessFlags.Read);
        builder.AllowGlobalStateModification(true);
        builder.AllowPassCulling(false);
        builder.SetRenderFunc(static (PassData pass, UnsafeGraphContext context) =>
        {
            CommandBuffer commands = CommandBufferHelpers.GetNativeCommandBuffer(context.cmd);
            context.cmd.SetGlobalTexture(DepthTexture, pass.Depth);
            context.cmd.SetRenderTarget(pass.Clouds);
            commands.ClearRenderTarget(false, true, Color.clear);
            commands.DrawProceduralIndirect(Matrix4x4.identity, pass.Owner._smoke, 0,
                MeshTopology.Triangles, pass.Owner._smokeArgs);
            // Limit the finished plume. Lowering the opacity of individual
            // puffs still hides the ground when many layers overlap. Reuse
            // the same target for steam so the toggle never fades steam.
            if (pass.Owner._fadeSmoke)
            {
                commands.Blit((RTHandle)pass.Clouds, (RTHandle)pass.Color, pass.Owner._smoke, 1);
                context.cmd.SetRenderTarget(pass.Clouds);
                commands.ClearRenderTarget(false, true, Color.clear);
            }
            commands.DrawProceduralIndirect(Matrix4x4.identity, pass.Owner._steam, 0,
                MeshTopology.Triangles, pass.Owner._steamArgs);
            var composite = pass.Owner._fadeSmoke ? pass.Owner._steam : pass.Owner._smoke;
            commands.Blit((RTHandle)pass.Clouds, (RTHandle)pass.Color, composite, 1);
        });

        if (_width == descriptor.width && _height == descriptor.height) return;
        _width = descriptor.width;
        _height = descriptor.height;
        _log.Info($"wildfire_cloud_composite pipeline=urp_graph width={_width} height={_height}");
    }

    public void Dispose() => RenderPipelineManager.beginCameraRendering -= Enqueue;

    private sealed class PassData
    {
        public TimberbornCloudComposite Owner = null!;
        public TextureHandle Clouds;
        public TextureHandle Color;
        public TextureHandle Depth;
    }
}
