using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace Wildfire.UnityBatchmode
{
    public static class GridCost
    {
        public static void Measure()
        {
            var fixture = Fixture.Load(Environment.GetEnvironmentVariable("WILDFIRE_FIXTURE"));
            var shader = FireSimBatchmodeRunner.LoadComputeShader(Path.GetFullPath(Path.Combine(Application.dataPath, "../../FireSim.compute")));
            UnityEngine.Debug.Log($"WILDFIRE_COST {SystemInfo.graphicsDeviceType} {SystemInfo.graphicsDeviceName}");
            using var output = new StreamWriter(Environment.GetEnvironmentVariable("WILDFIRE_BENCH"));
            output.WriteLine("width,height,depth,source,batch,sample,cpuSubmitMs,waitAndCountMs,deltas");
            Run(shader, fixture, output, 32, 32, 16);
            Run(shader, fixture, output, 100, 50, 34);
            Run(shader, fixture, output, 256, 256, 24);
            Run(shader, fixture, output, 256, 256, 32);
        }

        private static void Run(ComputeShader shader, Fixture fixture, TextWriter output, int x, int y, int z)
        {
            int n = checked(x*y*z);
            int kernel = shader.FindKernel("SimulateFullGrid");
            fixture.grid = new FixtureGrid { width = x, height = y, depth = z };
            using var resistance = FireSimBatchmodeRunner.BindUnmanagedField(shader, kernel, n);
            using var material = new MaterialHandoffFixtureBuffers(fixture, n, 1);
            using var cells = new ComputeBuffer(n, 4, ComputeBufferType.Structured);
            using var result = new ComputeBuffer(n, 4, ComputeBufferType.Structured);
            using var changes = new ComputeBuffer(n, 16, ComputeBufferType.Structured);
            using var events = new ComputeBuffer(2*n, 20, ComputeBufferType.Append);
            using var visual = new ComputeBuffer(n, 16, ComputeBufferType.Structured);
            using var air = new ComputeBuffer(n, 4, ComputeBufferType.Structured);
            using var nextAir = new ComputeBuffer(n, 4, ComputeBufferType.Structured);
            using var fields = new ComputeBuffer(n, 4, ComputeBufferType.Structured);
            using var counter = new ComputeBuffer(1, 4, ComputeBufferType.Raw);
            var data = new uint[n];
            var count = new uint[1];
            fields.SetData(data);
            air.SetData(data);
            material.Upload(1);
            var clock = new Stopwatch();
            int center = x/2 + x*(y/2 + y*(z/2));
            // Re-dispatch identical input, never swap. This isolates one step from fire evolution.
            foreach (int batch in new[] { 1, 4 })
            foreach (int source in new[] { 0, 1 })
            {
                // Tracked solid material, burning level 7, dry, maximum heat, fuel and flammability.
                data[center] = source == 0 ? 0u : 0xF3FFu;
                cells.SetData(data);
                for (int sample = -5; sample < 30; sample++)
                {
                    clock.Restart();
                    for (int step = 0; step < batch; step++)
                    {
                        events.SetCounterValue(0);
                        FireSimBatchmodeRunner.Bind(shader, kernel, fixture, 1, cells, result, changes, events, visual, air, nextAir, fields);
                        material.Bind(shader, kernel);
                        shader.Dispatch(kernel, (x+7)/8, (y+7)/8, (z+3)/4);
                    }
                    double submit = clock.Elapsed.TotalMilliseconds;
                    ComputeBuffer.CopyCount(events, counter, 0);
                    counter.GetData(count);
                    double wait = clock.Elapsed.TotalMilliseconds - submit;
                    if (sample >= 0)
                        output.WriteLine(FormattableString.Invariant($"{x},{y},{z},{source},{batch},{sample},{submit/batch},{wait/batch},{count[0]}"));
                }
                var after = new uint[1];
                result.GetData(after, 0, center, 1);
                if ((source == 0 && after[0] != 0) || (source == 1 && (after[0] & 0xe000) == 0))
                    throw new InvalidOperationException($"Unexpected center {after[0]} for source {source}");
                UnityEngine.Debug.Log($"WILDFIRE_COST cells={n} source={source} batch={batch} center={after[0]} events={count[0]}");
            }
        }
    }
}
