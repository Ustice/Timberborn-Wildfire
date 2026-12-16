using System;
using System.Linq;
using UnityEngine;

namespace Wildfire.UnityBatchmode
{
    // Executes the imported kernel on the licensed Editor's actual graphics device.
    internal static class SmokeCompactionValidation
    {
        public static void Run(ComputeShader shader)
        {
            if (!SystemInfo.supportsComputeShaders)
                throw new InvalidOperationException("Smoke compaction validation requires a compute-capable graphics device.");

            var dense = Enumerable.Repeat(new Vector4(0, .5f, .3f, 0), 8).ToArray();
            Check(shader, 2, 2, 2, dense, new[] { 0x80000000u });
            Check(shader, 2, 2, 2, dense, new uint[] { 0, 1, 2, 3 }, 4);
            Check(shader, 2, 2, 2, dense, Array.Empty<uint>(), 0);
            dense[7].y = .1f;
            Check(shader, 2, 2, 2, dense, Enumerable.Range(0, 8).Select(x => (uint)x).ToArray());
            dense[7].y = 0;
            Check(shader, 2, 2, 2, dense, Enumerable.Range(0, 7).Select(x => (uint)x).ToArray());

            var odd = new Vector4[27];
            foreach (int i in new[] { 0, 1, 3, 4, 9, 10, 12, 13 }) odd[i].y = .5f;
            odd[26].y = .012f; // Fading plume edge is still above the existing render cutoff.
            Check(shader, 3, 3, 3, odd, new[] { 0x80000000u, 26u });
            odd[26].y = .01f;
            Check(shader, 3, 3, 3, odd, new[] { 0x80000000u });
            Check(shader, 3, 3, 3, new Vector4[27], Array.Empty<uint>());
            Debug.Log("wildfire_smoke_compaction_validation passed_cases=8 input_fields_unchanged=true");
        }

        private static void Check(ComputeShader shader, int width, int height, int depth,
            Vector4[] fields, uint[] expected, int? visibleCount = null)
        {
            using (var smoothed = new ComputeBuffer(fields.Length, sizeof(float) * 4))
            using (var visible = new ComputeBuffer(fields.Length, sizeof(uint), ComputeBufferType.Append))
            using (var count = new ComputeBuffer(1, sizeof(uint), ComputeBufferType.Raw))
            {
                int kernel = shader.FindKernel("CompactSmoke");
                smoothed.SetData(fields);
                visible.SetCounterValue(0);
                shader.SetInt("_CellCount", fields.Length);
                shader.SetInt("_VisibleCellCount", visibleCount ?? fields.Length);
                shader.SetInts("_GridSize", width, height, depth);
                shader.SetBuffer(kernel, "_SmoothedFields", smoothed);
                shader.SetBuffer(kernel, "_VisibleSmokeCells", visible);
                shader.Dispatch(kernel, (fields.Length + 63) / 64, 1, 1);
                ComputeBuffer.CopyCount(visible, count, 0);
                var counts = new uint[1];
                count.GetData(counts);
                var actual = new uint[counts[0]];
                if (actual.Length > 0) visible.GetData(actual, 0, 0, actual.Length);
                if (!actual.OrderBy(x => x).SequenceEqual(expected.OrderBy(x => x)))
                    throw new InvalidOperationException("Smoke compaction produced unexpected visible cell identities.");
                var retained = new Vector4[fields.Length];
                smoothed.GetData(retained);
                if (!fields.SequenceEqual(retained))
                    throw new InvalidOperationException("Smoke compaction changed its input fields.");
            }
        }
    }
}
