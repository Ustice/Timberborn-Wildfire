using System;
using System.IO;
using UnityEngine;

namespace Wildfire.Playground
{
    public static class PlumeCapture
    {
        public static void Run()
        {
            string path=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            Directory.CreateDirectory(path);
            var old = RenderTexture.active;
            var frame = new Texture2D(PlumeView.Width,PlumeView.Height,TextureFormat.RGBA32,false,true);
            try
            {
                foreach (AirScene scene in Enum.GetValues(typeof(AirScene)))
                foreach (int pressure in new[] { 0,24 })
                {
                    using var view = new PlumeView(scene,4);
                    using var raw = File.Create(Path.Combine(path,$"{scene}-4-{pressure}.rgba"));
                    for (int i=1;i<=100;i++)
                    {
                        for(int j=0;j<4;j++) view.Volume.Step(pressure);
                        RenderTexture.active=view.Draw();
                        frame.ReadPixels(new Rect(0,0,frame.width,frame.height),0,0,false);
                        RenderTexture.active=old;
                        raw.Write(frame.GetRawTextureData());
                    }
                    Debug.Log($"RENDER {scene} {pressure}");
                }
            }
            finally
            {
                RenderTexture.active=old;
                UnityEngine.Object.DestroyImmediate(frame);
            }
        }
    }
}
