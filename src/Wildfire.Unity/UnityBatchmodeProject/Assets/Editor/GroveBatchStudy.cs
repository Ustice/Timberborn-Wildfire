using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;
using Stopwatch=System.Diagnostics.Stopwatch;
using Batch=Wildfire.Playground.GroveVolume.Batch;

namespace Wildfire.Playground
{
    public static class GroveBatchStudy
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var pines=File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var file=File.CreateText(Path.Combine(dir,"batch.csv"));
            file.WriteLine("patches,tick,first,separate_ms,batch_ms");
            foreach (int count in new[]{1,2,4,8}) Measure(count);

            void Measure(int count)
            {
                var serial=new GroveVolume[count];
                using var group=new Batch(air,exchange,count);
                var water=new double[count][];
                var input=new Batch.Input[count];
                try
                {
                    for (int i=0;i<count;i++)
                    {
                        serial[i]=new GroveVolume(air,exchange);
                        GrovePineStudy.Plant(pines,serial[i].Fuel,"patch",true,true);
                        GrovePineStudy.Plant(pines,group.Fuel(i),"patch",true,true);
                        water[i]=new double[GroveFuel.Count];
                    }
                    for (int i=0;i<count;i++) input[i]=new Batch.Input(water[i],.85f-.1f*i);
                    water[count-1][1]=double.NaN;
                    try { group.Step(input); throw new InvalidDataException("Invalid batch accepted"); }
                    catch (ArgumentException) {}
                    water[count-1][1]=0;
                    for (int t=0;t<1200;t+=4)
                    {
                        if (t==600)
                            for (int i=1;i<count;i+=2)
                                for (int j=7;j<water[i].Length;j+=16) water[i][j]=1;
                        bool grouped=t%8==0;
                        double a=Time(grouped,t), b=Time(!grouped,t);
                        file.WriteLine(FormattableString.Invariant($"{count},{t+4},{(grouped?"batch":"separate")},{(grouped?b:a):F4},{(grouped?a:b):F4}"));
                        if ((t+4)%120!=0) continue;
                        for (int i=0;i<count;i++)
                            if (!serial[i].Capture().AsSpan().SequenceEqual(group.Capture(i)))
                                throw new InvalidDataException($"Batch mismatch at step {t+4} in grove {i}");
                    }
                    file.Flush();
                    Debug.Log($"BATCH {count} patches matched {10*count} states");
                }
                finally { foreach (var patch in serial) patch?.Dispose(); }

                double Time(bool grouped,int t)
                {
                    var watch=Stopwatch.StartNew();
                    for (int j=0;j<4;j++)
                    {
                        if (grouped)
                        {
                            for (int i=0;i<count;i++)
                                input[i]=new Batch.Input(water[i],.85f-.1f*i,t+j==40+8*i?67:-1);
                            group.Step(input);
                        }
                        else
                            for (int i=0;i<count;i++)
                                serial[i].Step(water[i],.85f-.1f*i,t+j==40+8*i?67:-1);
                    }
                    return watch.Elapsed.TotalMilliseconds;
                }
            }
        }
    }
}
