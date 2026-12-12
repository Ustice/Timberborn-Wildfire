using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Replay the average of five trunk depths. This intentionally loses the
    // spatial pattern of drainage. All trees beyond the strip stay dry.
    public static class GroveResponseStudy
    {
        public static void Run()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            var inputs=File.ReadAllLines(Path.Combine(dir,"pines.csv"));
            double[] curve=File.ReadLines(Path.Combine(dir,"living.csv"))
                .Where(line=>line.StartsWith("channel,"))
                .Skip(40).Select(line=>double.Parse(line.Split(',')[2],CultureInfo.InvariantCulture)).ToArray();
            if (curve.Length!=160 || curve[0]!=1 || curve[38]!=0)
                throw new InvalidDataException("Expected the native channel depth curve");
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            using var file=File.CreateText(Path.Combine(dir,"response.csv"));
            file.WriteLine("release,mode,step,tile,initial,remaining,heat,moisture,rate");
            foreach (int start in new[]{-1,25,34,40,24,26,27,28,29,30,31,32,33,35})
                Replay(start,"mean");
            Replay(25,"hold");
            Replay(25,"instant");

            void Replay(int start,string mode)
            {
                using var grove=new GroveVolume(air,exchange);
                GrovePineStudy.Plant(inputs,grove.Fuel,"patch",true,true);
                var water=new double[GroveFuel.Count];
                int first=0, dead=0;
                double spent=0, far=0;
                for (int t=0;t<4800;t++)
                {
                    if (start>=0 && t%24==0)
                    {
                        int index=t/24-start;
                        double depth=index<0 || index>=curve.Length ? 0 : curve[index];
                        if (index>=20 && mode!="mean") depth=mode=="hold" ? curve[19] : 0;
                        for (int i=7;i<water.Length;i+=GroveFuel.Width) water[i]=depth;
                    }
                    grove.Step(water,.85f,t==40 ? 67 : -1);
                    if (grove.Tick%24!=0) continue;
                    for (int i=0;i<GroveFuel.Count;i++)
                    {
                        var tree=grove.Fuel[i];
                        if (tree==null) continue;
                        bool beyond=i%GroveFuel.Width>7;
                        if (beyond && first==0 && tree.Spent>0) first=grove.Tick;
                        if (grove.Tick==4800)
                        {
                            if (tree.Damage==PineDamage.Exhausted) dead++;
                            spent+=tree.Spent;
                            if (beyond) far+=tree.Spent;
                        }
                        file.WriteLine(FormattableString.Invariant($"{start},{mode},{grove.Tick},{i},{tree.Initial:R},{tree.Remaining:R},{tree.Heat:R},{tree.Moisture:R},{tree.Rate:R}"));
                    }
                }
                file.Flush();
                Debug.Log(FormattableString.Invariant($"RESPONSE {start} {mode} dead={dead} spent={spent:F6} far={far:F6} first={first}"));
            }
        }
    }
}
