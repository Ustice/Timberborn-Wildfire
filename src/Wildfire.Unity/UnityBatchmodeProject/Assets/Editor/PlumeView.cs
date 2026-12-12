using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wildfire.Playground
{
    // GPU-only presentation. The simulation can run without either texture.
    internal sealed class PlumeView : IDisposable
    {
        public readonly AirVolume Volume;
        private readonly ComputeShader display;
        private readonly RenderTexture field, image;
        private readonly int pack, render;
        public const int Width=576, Height=432;
        private static ComputeShader Load(string name) =>
            AssetDatabase.LoadAssetAtPath<ComputeShader>($"Assets/{name}.compute")
            ?? throw new InvalidOperationException("Missing shader "+name);

        public PlumeView(AirScene scene, int scale)
        {
            Volume = new AirVolume(Load("Atmosphere"),scale,scene);
            try
            {
                display = UnityEngine.Object.Instantiate(Load("Plume"));
                pack = display.FindKernel("PackVolume");
                render = display.FindKernel("Render");
                field = new RenderTexture(Volume.Width,Volume.Height,0,RenderTextureFormat.RGFloat,RenderTextureReadWrite.Linear) {
                    dimension=TextureDimension.Tex3D, volumeDepth=Volume.Depth, enableRandomWrite=true,
                    wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
                };
                image = new RenderTexture(Width,Height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear) { enableRandomWrite=true };
                if(!field.Create() || !image.Create()) throw new InvalidOperationException("Cannot allocate plume textures");
                display.SetInts("Size",Volume.Width,Volume.Height,Volume.Depth);
                display.SetInt("Width",Width);
                display.SetInt("Height",Height);
                display.SetTexture(pack,"Packed",field);
                display.SetBuffer(render,"Solid",Volume.Walls);
                display.SetTexture(render,"Screen",image);
                display.SetTexture(render,"Density",field);
            }
            catch { Dispose(); throw; }
        }

        public RenderTexture Draw(TreeTrial tree = null, bool close = false)
        {
            display.SetBuffer(render,"Ash",tree?.Ash ?? Volume.Walls);
            display.SetInt("Tree",tree == null ? 0 : 1);
            if (tree != null)
                display.SetVector("Burn",new Vector4((float)tree.Fuel.Rate,tree.Depth,Volume.Wind,close ? 1 : 0));
            return Render();
        }

        private RenderTexture Render()
        {
            display.SetBuffer(pack,"Gas",Volume.Gas);
            display.Dispatch(pack,Volume.Width/8,Volume.Height/4,Volume.Depth/4);
            display.SetFloat("Time",Volume.Tick*AirVolume.StepSeconds);
            display.Dispatch(render,Width/8,Height/8,1);
            return image;
        }

        public void Dispose()
        {
            Volume.Dispose();
            UnityEngine.Object.DestroyImmediate(field);
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(display);
        }
    }
}
