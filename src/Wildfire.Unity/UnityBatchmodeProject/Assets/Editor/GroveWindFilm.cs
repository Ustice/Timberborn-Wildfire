using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static class GroveWindFilm
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var grove=GroveVolume.WithWind(air,exchange);
            grove.Fuel.Plant(8,4);
            var water=new double[GroveFuel.Count];
            var shader=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Editor/WindPlume.compute"));
            var field=new RenderTexture(64,48,0,RenderTextureFormat.RGFloat,RenderTextureReadWrite.Linear) {
                dimension=TextureDimension.Tex3D, volumeDepth=32, enableRandomWrite=true,
                wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
            };
            var render=new RenderTexture(640,640,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear) { enableRandomWrite=true };
            var frame=new Texture2D(640,640,TextureFormat.RGBA32,false,true);
            var old=RenderTexture.active;
            try
            {
                if (!field.Create() || !render.Create()) throw new InvalidOperationException("Wind film texture allocation failed");
                int pack=shader.FindKernel("Pack"), draw=shader.FindKernel("Render");
                if (pack<0 || draw<0 || !shader.IsSupported(pack) || !shader.IsSupported(draw))
                    throw new InvalidOperationException("Wind film kernels unavailable");
                shader.SetTexture(pack,"Packed",field);
                shader.SetTexture(draw,"Screen",render);
                shader.SetTexture(draw,"Density",field);
                using var raw=File.Create(Path.Combine(dir,"gusts.rgba"));
                for (int n=0;n<440;n++)
                {
                    var flow=n<50 ? Vector2.zero : n<150 ? new Vector2(1.15f,0) :
                        n<250 ? new Vector2(-1.15f,.32f) : n<320 ? new Vector2(.15f,-.95f) : Vector2.zero;
                    for (int j=0;j<2;j++) grove.Step(water,flow,grove.Tick==0 ? 72 : -1);
                    shader.SetBuffer(pack,"Gas",grove.Gas);
                    shader.Dispatch(pack,8,12,8);
                    shader.SetFloat("Time",grove.Tick*AirVolume.StepSeconds);
                    shader.SetFloat("Rate",(float)grove.Fuel[72].Rate);
                    shader.SetVector("Flow",new Vector4(flow.x,flow.y,0,0));
                    shader.Dispatch(draw,80,80,1);
                    RenderTexture.active=render;
                    frame.ReadPixels(new Rect(0,0,640,640),0,0,false);
                    RenderTexture.active=old;
                    raw.Write(frame.GetRawTextureData());
                }
                Debug.Log($"WIND rendered {raw.Length} bytes over {grove.Tick} steps");
            }
            finally
            {
                RenderTexture.active=old;
                UnityEngine.Object.DestroyImmediate(shader);
                UnityEngine.Object.DestroyImmediate(field);
                UnityEngine.Object.DestroyImmediate(render);
                UnityEngine.Object.DestroyImmediate(frame);
            }
        }
    }
}
