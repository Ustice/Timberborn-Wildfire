using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Wildfire.Playground
{
    // A cutaway of the four-sided column test, looking through the two near walls.
    public sealed class ChannelPreview : IDisposable
    {
        private readonly PreviewRenderUtility view = new PreviewRenderUtility();
        private readonly Mesh cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        private readonly Mesh ball = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
        private readonly Material material = new Material(Shader.Find("Standard")) { hideFlags = HideFlags.HideAndDontSave };
        private readonly MaterialPropertyBlock props = new MaterialPropertyBlock();

        public ChannelPreview()
        {
            var camera = view.camera;
            camera.orthographic = true;
            camera.orthographicSize = 3.85f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 50;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.06f, .12f, .14f);
            var target = new Vector3(0, 2.15f, 0);
            camera.transform.position = target + new Vector3(6, 4, -9);
            camera.transform.LookAt(target);
            view.lights[0].transform.rotation = Quaternion.Euler(48, -35, 0);
            view.lights[0].intensity = 1.3f;
            view.lights[1].transform.rotation = Quaternion.Euler(40, 140, 0);
            view.lights[1].intensity = .65f;
            view.ambientColor = Color.gray;
            material.SetFloat("_Glossiness", .12f);
        }

        private void Draw(Mesh mesh, Vector3 position, Vector3 size, Color color)
        {
            props.SetColor("_Color", color);
            view.DrawMesh(mesh, Matrix4x4.TRS(position, Quaternion.identity, size), material, 0, props);
        }

        private void Water(WaterSlice slice)
        {
            float depth = Mathf.Min(slice.Depth, slice.Ceiling - slice.Floor);
            if (depth <= 0) return;
            var color = Color.Lerp(new Color(.11f,.65f,.92f), new Color(.97f,.34f,.06f), slice.Taint);
            Draw(cube, new Vector3(0, slice.Floor - 4 + depth / 2, 0), new Vector3(1,depth,1), color);
        }

        private void Scene(ChannelReplay.Frame frame)
        {
            Draw(cube, new Vector3(0,-.35f,0), new Vector3(5,.56f,4), new Color(.48f,.29f,.18f));
            Draw(cube, new Vector3(0,-.06f,0), new Vector3(5,.12f,4), new Color(.36f,.56f,.25f));
            if (frame.Tick >= 3 || frame.Low.Ceiling == 6)
            {
                for (int i = 0; i < 5; i++)
                {
                    var wall = Color.Lerp(new Color(.32f,.21f,.14f), new Color(.67f,.48f,.32f), i/5f);
                    Draw(cube, new Vector3(-1,i+.5f,0), new Vector3(1,.98f,1), wall);
                    Draw(cube, new Vector3(0,i+.5f,1), new Vector3(1,.98f,1), wall);
                }
            }
            if (frame.Low.Ceiling == 6)
                Draw(cube, new Vector3(0,1.96f,0), new Vector3(1,.08f,1), new Color(.98f,.69f,.27f));
            Water(frame.Low);
            if (frame.High.Floor != frame.Low.Floor) Water(frame.High);

            // Reference tree outside the four obstacle cells. It has no simulation state.
            var root = new Vector3(1.75f,0,1f);
            Draw(cube, root+Vector3.up*.8f, new Vector3(.24f,1.6f,.24f), new Color(.4f,.23f,.11f));
            Draw(ball, root+Vector3.up*1.68f, new Vector3(.74f,.72f,.74f), new Color(.1f,.41f,.25f));
            Draw(ball, root+Vector3.up*2.24f, new Vector3(.55f,.60f,.55f), new Color(.19f,.58f,.31f));
            Draw(ball, root+Vector3.up*2.8f, new Vector3(.36f,.55f,.36f), new Color(.51f,.72f,.3f));
            view.Render();
        }

        internal void Show(Rect rect, ChannelReplay.Frame frame)
        {
            if (Event.current.type != EventType.Repaint) return;
            view.BeginPreview(rect, GUIStyle.none);
            Scene(frame);
            GUI.DrawTexture(rect, view.EndPreview());
        }

        public static void Capture()
        {
            var dir = Environment.GetEnvironmentVariable("WILDFIRE_RENDER_DIR");
            var replay = new ChannelReplay(File.ReadLines(Environment.GetEnvironmentVariable("WILDFIRE_CHANNEL_TRACE")));
            using var preview = new ChannelPreview();
            foreach (var tick in new[] { 10, 18, 26, 34, 50, 58 })
            {
                replay.Seek(tick - 1);
                preview.view.BeginStaticPreview(new Rect(0,0,512,512));
                preview.Scene(replay.Current);
                var image = preview.view.EndStaticPreview();
                File.WriteAllBytes(Path.Combine(dir, $"channel-{tick}.png"), image.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(image);
            }
            Debug.Log("Channel preview rendered");
        }

        public void Dispose()
        {
            view.Cleanup();
            UnityEngine.Object.DestroyImmediate(material);
        }
    }
}
