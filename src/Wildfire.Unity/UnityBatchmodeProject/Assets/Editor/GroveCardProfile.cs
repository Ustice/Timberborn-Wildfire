using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Wildfire.Core;
using Object=UnityEngine.Object;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace Wildfire.Playground
{
    public static partial class GroveCardChecks
    {
        // This editor-only readback checks all 800 lists. The live renderer
        // issues its draw straight from the GPU without inspecting the list.
        public static void Profile()
        {
            string dir=Environment.GetEnvironmentVariable("AIR_OUTPUT");
            using var counts=File.CreateText(Path.Combine(dir,"cards.csv"));
            using var times=File.CreateText(Path.Combine(dir,"times.csv"));
            counts.WriteLine("step,smoke,trees,drawn");
            times.WriteLine("step,pair,mesh_ms,cards_ms");
            var original=new Material(Load<Shader>("Field.shader"));
            var compact=new Material(Load<Shader>("FieldCards.shader"));
            using var history=new ComputeBuffer(Smoke,8);
            using var rates=new ComputeBuffer(Tiles,8);
            using var display=new GroveDisplay(Load<ComputeShader>("GroveDisplay.compute"),2,new GroveExtent(32,16));
            using var cards=new GroveCards(Load<ComputeShader>("FieldCull.compute"),history,Tiles,compact);
            var snapshot=Object.Instantiate(Load<ComputeShader>("FieldHistory.compute"));
            int kernel=snapshot.FindKernel("Snapshot");
            snapshot.SetBuffer(kernel,"Gas",display.Field);
            snapshot.SetBuffer(kernel,"History",history);
            var gas=new Vector2[Smoke];
            var fire=new Vector2[Tiles];
            var visible=new uint[Smoke+1];
            var args=new uint[4];
            Mesh mesh=null;
            int[] rises=null;
            foreach (var mat in new[]{original,compact})
            {
                mat.SetBuffer("History",history);
                mat.SetBuffer("TreeRates",rates);
                mat.SetInt("Grove",1);
                mat.SetInt("Columns",32);
                mat.SetInt("SmokeCount",Smoke);
                mat.SetVector("Origin",Vector3.zero);
            }
            try { GroveForestStudy.ReplayCards(Capture); }
            finally
            {
                Object.DestroyImmediate(snapshot);
                Object.DestroyImmediate(mesh);
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(compact);
            }

            void Capture(GroveVolume grove,int[] pines,int[] heights)
            {
                if (!mesh)
                {
                    rises=heights.Select(h=>h-3).ToArray();
                    mesh=MeshFor(pines,rises);
                    int bytes=mesh.vertexCount*mesh.GetVertexBufferStride(0)+4*(int)mesh.GetIndexCount(0);
                    Debug.Log($"CARDS original {bytes} compact {cards.BufferBytes}");
                }
                display.Refresh(grove);
                snapshot.SetInt("First",grove.Tick==4 ? 1 : 0);
                snapshot.Dispatch(kernel,Smoke/128,1,1);
                foreach (int i in pines) fire[i]=new Vector2(fire[i].y,(float)grove.Fuel[i].Rate);
                rates.SetData(fire);
                cards.Update(fire,rises);
                history.GetData(gas);
                cards.Visible.GetData(visible);
                cards.Args.GetData(args);
                int smoke=0;
                for (int i=0;i<Smoke;i++)
                    if (Math.Max(gas[i].x,gas[i].y)>.001f && visible[++smoke]!=i)
                        throw new InvalidDataException($"Wrong smoke order at {grove.Tick} cell {i}");
                int hot=fire.Count(v=>v.x>0 || v.y>0);
                int n=smoke+hot*200;
                if (visible[0]!=smoke || hot!=cards.ActiveTrees || args[0]!=n*6 || args[1]!=1 || args[2]!=0 || args[3]!=0)
                    throw new InvalidDataException("Wrong count at "+grove.Tick);
                counts.WriteLine($"{grove.Tick},{smoke},{hot},{n}");
                if (grove.Tick is not (40 or 320 or 1008 or 1264 or 1600 or 2944 or 3200)) return;
                foreach (var mat in new[]{original,compact})
                {
                    mat.SetFloat("Wind",.25f);
                    mat.SetFloat("WindZ",-.12f);
                    mat.SetFloat("Clock",grove.Tick*.15f);
                }
                foreach (float blend in new[]{0f,1f,.5f})
                {
                    original.SetFloat("Progress",blend);
                    compact.SetFloat("Progress",blend);
                    var a=Draw(original,mesh,null);
                    var b=Draw(compact,null,cards.Args);
                    if (!a.SequenceEqual(b)) throw new InvalidDataException($"Image changed at {grove.Tick} blend {blend}");
                }
                Debug.Log($"CARDS step {grove.Tick} matched 3 renders, smoke {smoke} trees {hot} total {n}");
                TimePair(times,grove.Tick,original,mesh,compact,cards,fire,rises);
            }
        }

        // Paired, blocking offscreen timings, including selection and one
        // fence per batch. Neither a device timer nor a gameplay FPS test.
        private static void TimePair(StreamWriter output,int step,Material original,Mesh mesh,
            Material compact,GroveCards cards,Vector2[] fire,int[] rises)
        {
            var target=RenderTexture.GetTemporary(640,400,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var pixel=new Texture2D(1,1,TextureFormat.RGBA32,false,true);
            var prior=RenderTexture.active;
            try
            {
                using var before=Record(target,original,mesh,null);
                using var after=Record(target,compact,null,cards.Args);
                double Sample(bool pack)
                {
                    const int repeats=8;
                    var clock=Stopwatch.StartNew();
                    for (int i=0;i<repeats;i++)
                    {
                        if (pack) cards.Update(fire,rises);
                        Graphics.ExecuteCommandBuffer(pack ? after : before);
                    }
                    RenderTexture.active=target;
                    pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);
                    return clock.Elapsed.TotalMilliseconds/repeats;
                }

                for (int i=-2;i<20;i++)
                {
                    bool newFirst=(i&1)!=0;
                    double first=Sample(newFirst),second=Sample(!newFirst);
                    if (i<0) continue;
                    double oldMs=newFirst ? second : first,newMs=newFirst ? first : second;
                    output.WriteLine(FormattableString.Invariant($"{step},{i},{oldMs:R},{newMs:R}"));
                }
            }
            finally
            {
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixel);
            }
        }
    }
}
