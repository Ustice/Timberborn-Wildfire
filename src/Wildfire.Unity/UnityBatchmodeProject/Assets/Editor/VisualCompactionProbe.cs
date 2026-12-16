using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Wildfire.UnityBatchmode
{
    // Runs the actual smoothing/append/count-copy protocol on the licensed Unity GPU.
    public static class VisualCompactionProbe
    {
        private const int Count = 1025; // Includes a partial final thread group.
        public static void Run()
        {
            try
            {
                string source = Path.GetFullPath(Path.Combine(Application.dataPath, "../../WildfireSmoothing.compute"));
                const string asset = "Assets/WildfireGenerated/WildfireSmoothing.compute";
                Directory.CreateDirectory(Path.GetDirectoryName(asset));
                File.Copy(source, asset, true);
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var shader = AssetDatabase.LoadAssetAtPath<ComputeShader>(asset);
                if (!SystemInfo.supportsComputeShaders || shader == null) throw new Exception("Compute shader unavailable");
                Verify(shader);
                Debug.Log("wildfire_visual_compaction_probe passed=core-flash,cutaway,thresholds,stalled-frame,frame-rate,fade,empty-reset,all-active,tail-cell,indirect-count");
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        private static void Verify(ComputeShader shader)
        {
            using (var visual = new ComputeBuffer(Count, 16))
            using (var transport = new ComputeBuffer(Count, 4))
            using (var smoothed = new ComputeBuffer(Count, 16))
            using (var flame = new ComputeBuffer(Count, 4, ComputeBufferType.Append))
            using (var smoke = new ComputeBuffer(Count, 4, ComputeBufferType.Append))
            using (var steam = new ComputeBuffer(Count, 4, ComputeBufferType.Append))
            using (var args = new ComputeBuffer(4, 4, ComputeBufferType.IndirectArguments))
            {
                int kernel = shader.FindKernel("SmoothFields");
                shader.SetBuffer(kernel, "_VisualFields", visual);
                shader.SetBuffer(kernel, "_AtmosphericFields", transport);
                shader.SetBuffer(kernel, "_SmoothedFields", smoothed);
                shader.SetBuffer(kernel, "_VisibleFlameCells", flame);
                shader.SetBuffer(shader.FindKernel("CompactSmoke"), "_SmoothedFields", smoothed);
                shader.SetBuffer(kernel, "_VisibleSteamCells", steam);
                shader.SetInt("_CellCount", Count);
                shader.SetInt("_VisibleCellCount", Count);
                shader.SetFloat("_FireUpSpeed", 4); shader.SetFloat("_FireDownSpeed", 2);
                shader.SetFloat("_SmokeUpSpeed", 2.8f); shader.SetFloat("_SmokeDownSpeed", .72f);
                shader.SetFloat("_SteamUpSpeed", 3.1f); shader.SetFloat("_SteamDownSpeed", .7f);
                visual.SetData(new Vector4[Count]); transport.SetData(new uint[Count]);
                var values = new Vector4[Count];
                values[0] = new Vector4(.014f, .010f, 0, .014f);
                values[1] = new Vector4(.016f, .012f, 0, .016f);
                values[Count - 1] = new Vector4(0, 1, .5f, 1);
                smoothed.SetData(values);
                int flash = shader.FindKernel("FlashCore");
                shader.SetBuffer(flash, "_SmoothedFields", smoothed);
                shader.SetInt("_FlashCell", Count - 1);
                shader.Dispatch(flash, 1, 1, 1);
                var flashed = new Vector4[Count];
                smoothed.GetData(flashed);
                values[Count - 1].x = 1;
                if (!values.SequenceEqual(flashed)) throw new Exception("Core flash changed other cells or air channels");
                Dispatch(shader, kernel, 0, flame, smoke, steam);
                Expect(flame, args, 180, new uint[] { 1, Count - 1 });
                Expect(smoke, args, 48, new uint[] { 1, Count - 1 });
                Expect(steam, args, 48, new uint[] { 1, Count - 1 });
                Dispatch(shader, kernel, .1f, flame, smoke, steam);
                Expect(flame, args, 180, new uint[] { Count - 1 });
                Expect(smoke, args, 48, new uint[] { 1, Count - 1 });
                Expect(steam, args, 48, new uint[] { Count - 1 });
                // The fire animation caps elapsed time, even after a long stall.
                Dispatch(shader, kernel, 2, flame, smoke, steam);
                smoothed.GetData(values);
                if (Mathf.Abs(values[Count - 1].x - Mathf.Exp(-4f / 30)) > .0001f)
                    throw new Exception("Stalled frames skipped the flame fade");
                for (int j = 0; j < 64; j++) Dispatch(shader, kernel, 1f / 30, flame, smoke, steam);
                foreach (var buffer in new[] { flame, smoke, steam }) Expect(buffer, args, 48, Array.Empty<uint>());
                smoothed.SetData(new Vector4[Count]); // Below the draw cutoff still leaves a residual.
                visual.SetData(Enumerable.Repeat(new Vector4(1, 0, 0, 0), Count).ToArray());
                transport.SetData(Enumerable.Repeat(63u, Count).ToArray());
                Dispatch(shader, kernel, 1, flame, smoke, steam);
                smoothed.GetData(values);
                float first = values[0].x;
                if (Mathf.Abs(first - (1 - Mathf.Exp(-4f / 30))) > .0001f)
                    throw new Exception("Ignition jumped on a long frame");
                smoothed.SetData(new Vector4[Count]);
                Dispatch(shader, kernel, 1f / 60, flame, smoke, steam);
                Dispatch(shader, kernel, 1f / 60, flame, smoke, steam);
                smoothed.GetData(values);
                if (Mathf.Abs(first - values[0].x) > .0001f)
                    throw new Exception("Ignition depends on frame rate");
                var all = Enumerable.Range(0, Count).Select(x => (uint)x).ToArray();
                foreach (var buffer in new[] { flame, smoke, steam }) Expect(buffer, args, 48, all);

                // Hide the last cell while its flame builds, then reveal it on a paused frame.
                shader.SetInt("_VisibleCellCount", Count - 1);
                Dispatch(shader, kernel, 1f / 60, flame, smoke, steam);
                var visible = all.Take(Count - 1).ToArray();
                foreach (var buffer in new[] { flame, smoke, steam }) Expect(buffer, args, 48, visible);
                smoothed.GetData(values);
                if (values[Count - 1] != values[0] || values[0].x <= first)
                    throw new Exception("Cutaway changed or stalled hidden smoothing");
                shader.SetInt("_VisibleCellCount", Count);
                Dispatch(shader, kernel, 0, flame, smoke, steam);
                foreach (var buffer in new[] { flame, smoke, steam }) Expect(buffer, args, 48, all);
            }
        }

        private static void Dispatch(ComputeShader shader, int kernel, float elapsed, params ComputeBuffer[] lists)
        {
            foreach (var list in lists) list.SetCounterValue(0);
            shader.SetFloat("_DeltaTime", elapsed);
            int compact = shader.FindKernel("CompactSmoke");
            shader.SetInts("_GridSize", Count, 1, 1);
            shader.SetBuffer(compact, "_VisibleSmokeCells", lists[1]);
            shader.Dispatch(kernel, (Count + 63) / 64, 1, 1);
            shader.Dispatch(compact, (Count + 63) / 64, 1, 1);
        }

        private static void Expect(ComputeBuffer list, ComputeBuffer args, uint vertices, uint[] expected)
        {
            args.SetData(new uint[] { vertices, 0, 0, 0 });
            ComputeBuffer.CopyCount(list, args, sizeof(uint));
            var counts = new uint[4]; args.GetData(counts);
            if (!counts.SequenceEqual(new uint[] { vertices, (uint)expected.Length, 0, 0 }))
                throw new Exception("Indirect argument/count mismatch: " + string.Join(",", counts));
            if (expected.Length == 0) return;
            var actual = new uint[expected.Length]; list.GetData(actual, 0, 0, actual.Length);
            Array.Sort(actual);
            if (!actual.SequenceEqual(expected)) throw new Exception("Visible cell identity mismatch");
        }
    }
}
