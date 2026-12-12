using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static class GroveChecks
    {
        private static ComputeShader Load(string name) =>
            AssetDatabase.LoadAssetAtPath<ComputeShader>($"Assets/{name}.compute");

        public static void Run()
        {
            foreach (var scale in new[]{2,3,4}) Exchange(scale);
            var dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            Directory.CreateDirectory(dir);
            using var table=File.CreateText(Path.Combine(dir,"display.csv"));
            table.WriteLine("scale,tick,smoke,heat,smokeError,heatError,spent");
            using var baseline=new MemoryStream();
            for(int quality=0; quality<=4; quality++)
            {
                if(quality==1) continue;
                baseline.Position=0;
                using var grove=new GroveVolume(Load("Atmosphere"),Load("Grove"));
                using var display=quality==0 ? null : new GroveDisplay(Load("GroveDisplay"),quality);
                GroveStudy.PlantConnected(grove.Fuel);
                var water=new double[GroveFuel.Count];
                using var write=new BinaryWriter(baseline,System.Text.Encoding.UTF8,true);
                using var read=new BinaryReader(baseline,System.Text.Encoding.UTF8,true);
                for(int t=0;t<2400;t++)
                {
                    if(t==200)
                        for(int i=7;i<water.Length;i+=16) water[i]=.2463977;
                    grove.Step(water,.85f,t==40 ? 67 : -1);
                    if (display!=null && t%4==3) display.Refresh(grove);
                    double spent=0;
                    for(int i=0;i<water.Length;i++)
                    {
                        var tree=grove.Fuel[i];
                        if(tree==null) continue;
                        spent+=tree.Spent;
                        Check(tree.Remaining); Check(tree.Rate); Check(tree.Heat); Check(tree.Moisture);
                        Check(grove.Transfer(i));
                    }
                    if(grove.Tick%80==0)
                    {
                        var total=Sum(grove.Gas,GroveVolume.Scale);
                        var shown=display==null ? total : Sum(display.Field,quality);
                        double smoke=shown.smoke-total.smoke, heat=shown.heat-total.heat;
                        if (!(Math.Abs(smoke)<.0001 && Math.Abs(heat)<.0001))
                            throw new InvalidDataException($"Resampling changed totals at {quality} {grove.Tick}");
                        table.WriteLine(FormattableString.Invariant($"{quality},{grove.Tick},{total.smoke:F6},{total.heat:F6},{smoke:E4},{heat:E4},{spent:F6}"));
                    }
                }
                void Check(double value)
                {
                    if(!double.IsFinite(value)) throw new InvalidDataException("Nonfinite grove state");
                    if(quality==0) write.Write(value);
                    else if(read.ReadDouble()!=value)
                        throw new InvalidDataException($"Display changed tree state at {quality} {grove.Tick}");
                }
                Debug.Log($"GROVE verified display {quality}");
            }
        }

        private static (double smoke,double heat) Sum(ComputeBuffer buffer,int scale)
        {
            var data=new Vector2[buffer.count];
            buffer.GetData(data);
            double smoke=0, heat=0;
            foreach(var cell in data)
            {
                if (!(cell.x>=0 && cell.y>=0)) throw new InvalidDataException("Invalid gas");
                smoke+=cell.x;
                heat+=cell.y;
            }
            int volume=scale*scale*scale;
            return (smoke/volume,heat/volume);
        }

        private static void Exchange(int scale)
        {
            var shader=Load("Grove");
            int k=shader.FindKernel("Exchange");
            using var input=new ComputeBuffer(GroveFuel.Count,8);
            using var uptake=new ComputeBuffer(GroveFuel.Count,4);
            using var gas=new ComputeBuffer(16*12*8*scale*scale*scale,8);
            var state=new Vector2[GroveFuel.Count];
            for(int i=0;i<state.Length;i++) state[i]=new Vector2(0,-1);
            state[1]=new Vector2(0,1);
            state[2]=new Vector2(0,4);
            input.SetData(state);
            var data=new Vector2[gas.count];
            for(int i=0;i<data.Length;i++) data[i]=new Vector2(.5f,3);
            gas.SetData(data);
            shader.SetInt("Scale",scale);
            shader.SetInt("Layers",12*scale);
            shader.SetInt("Columns",16);
            shader.SetFloat("Dt",AirVolume.StepSeconds);
            shader.SetFloat("Absorption",CanopyHeat.Uptake);
            shader.SetBuffer(k,"Exposure",uptake);
            shader.SetBuffer(k,"Trees",input);
            shader.SetBuffer(k,"Gas",gas);
            var credit=new float[state.Length];
            for(int t=0;t<4;t++)
            {
                shader.SetInt("First",t==0 ? 1 : 0);
                shader.Dispatch(k,4,2,1);
                uptake.GetData(credit);
                var total=Sum(gas,scale);
                double expected=4*(1-Math.Pow(1-CanopyHeat.Uptake,t+1));
                if (Math.Abs(expected-credit[1])>.00001 || credit[0]!=0 || credit[2]!=0 ||
                    Math.Abs(total.heat+credit[1]-4608)>.00001 || total.smoke!=768)
                    throw new InvalidDataException($"Exchange failed at scale {scale}, step {t}");
            }
        }
    }
}
