using System;
using UnityEngine;

namespace Wildfire.UnityBatchmode
{
    internal static class CloudCompositeValidation
    {
        public static void Run(Shader shader)
        {
            var material = new Material(shader);
            var source = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var target = new RenderTexture(8, 8, 0, RenderTextureFormat.ARGBFloat,
                RenderTextureReadWrite.Linear);
            var readback = new Texture2D(8, 8, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                target.Create();
                Check(new Color(.5f, .25f, .125f, 1) * Mathf.Log(5, 2), .5f, new Color(.25f, .125f, .5625f, 1));
                Check(new Color(.8f, .4f, .2f, 1) * -Mathf.Log(.9f, 2), .5f, new Color(.08f, .04f, .92f, 1));
                Check(Color.clear, .5f, Color.blue);
                Check(new Color(.1f, .2f, .3f, 1) * 16, .195f, new Color(.0195f, .039f, .8635f, 1));
                // Half-transparent red and quarter-transparent green transmit 1/8 of the scene.
                Color overlap = Color.red + 2 * Color.green;
                Check(overlap, 1, new Color(7f / 24, 7f / 12, .125f, 1));
                Check(overlap, .6f, new Color(.2f, .4f, .4f, 1));
                Debug.Log("wildfire_cloud_composite_validation passed_cases=6 preserves_background=true");
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(readback);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
            }

            void Check(Color cloud, float limit, Color expected)
            {
                source.SetPixel(0, 0, cloud);
                source.Apply();
                material.SetFloat("_OpacityLimit", limit);
                RenderTexture.active = target;
                GL.Clear(false, true, Color.blue);
                Graphics.Blit(source, target, material, 1);
                RenderTexture.active = target;
                readback.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
                Color actual = readback.GetPixel(4, 4);
                for (int channel = 0; channel < 4; channel++)
                    if (!(Mathf.Abs(actual[channel] - expected[channel]) <= .003f))
                        throw new InvalidOperationException("Cloud composite mismatch: " + actual + " expected " + expected);
            }
        }
    }
}
