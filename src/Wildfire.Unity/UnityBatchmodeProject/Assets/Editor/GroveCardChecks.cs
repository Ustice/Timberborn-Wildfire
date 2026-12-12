using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Wildfire.Playground
{
    public static partial class GroveCardChecks
    {
        private const int Smoke=32*16*12*8, Tiles=512;
        private static T Load<T>(string asset) where T:Object =>
            AssetDatabase.LoadAssetAtPath<T>("Assets/"+asset) ?? throw new FileNotFoundException(asset);

        public static void Run()
        {
            var original=new Material(Load<Shader>("Field.shader"));
            var compact=new Material(Load<Shader>("FieldCards.shader"));
            using var history=new ComputeBuffer(Smoke,8);
            using var rates=new ComputeBuffer(Tiles,8);
            using var cards=new GroveCards(Load<ComputeShader>("FieldCull.compute"),history,Tiles,compact);
            var gas=new Vector2[Smoke];
            var fire=new Vector2[Tiles];
            var heights=Enumerable.Range(0,Tiles).Select(i=>i%3-1).ToArray();
            var trees=Enumerable.Range(0,140).Select(i=>i*3+34).ToArray();
            var baseline=MeshFor(trees,heights);
            foreach (var mat in new[]{original,compact})
            {
                if (!mat.shader.isSupported || ShaderUtil.ShaderHasError(mat.shader))
                    throw new InvalidDataException("Invalid shader "+mat.name);
                mat.SetBuffer("History",history);
                mat.SetBuffer("TreeRates",rates);
                mat.SetInt("Grove",1);
                mat.SetInt("Columns",32);
                mat.SetInt("SmokeCount",Smoke);
                mat.SetVector("Origin",Vector3.zero);
                mat.SetFloat("Wind",.4f);
                mat.SetFloat("WindZ",-.7f);
                mat.SetFloat("Clock",12.125f);
            }
            foreach (string scene in new[]{"cold","one","mixed","full"})
            {
                for (int i=0;i<Smoke;i++)
                    gas[i]=scene switch
                    {
                        "mixed" => new Vector2(i%13==0 ? .11f : .001f,i%37==0 ? .28f : 0),
                        "full" => new Vector2(.007f,.009f),
                        _ => Vector2.zero
                    };
                foreach (int i in trees)
                    fire[i]=scene switch
                    {
                        "one" when i==trees[5] => Vector2.one,
                        "mixed" => new Vector2(i%11==0 ? 1 : 0,i%17==0 ? .63f : 0),
                        "full" => Vector2.one,
                        _ => Vector2.zero
                    };
                history.SetData(gas);
                rates.SetData(fire);
                cards.Update(fire,heights);
                var expected=Enumerable.Range(0,Smoke).Where(i=>gas[i].x>.001f || gas[i].y>.001f).ToArray();
                var visible=new uint[Smoke+1];
                var args=new uint[4];
                cards.Visible.GetData(visible);
                cards.Args.GetData(args);
                int hot=fire.Count(v=>v.x>0 || v.y>0);
                int vertices=6*(expected.Length+200*hot);
                if (visible[0]!=expected.Length || hot!=cards.ActiveTrees ||
                    !args.SequenceEqual(new uint[]{(uint)vertices,1,0,0}) ||
                    expected.Where((id,j)=>id!=visible[j+1]).Any())
                    throw new InvalidDataException($"Wrong draw list {scene} smoke={visible[0]} expected={expected.Length} args={string.Join(",",args)}");
                foreach (float progress in new[]{0f,.5f,1f})
                {
                    original.SetFloat("Progress",progress);
                    compact.SetFloat("Progress",progress);
                    var a=Draw(original,baseline,null);
                    var b=Draw(compact,null,cards.Args);
                    int different=a.Where((c,i)=>!c.Equals(b[i])).Count();
                    int painted=a.Count(c=>c.a!=0);
                    Debug.Log($"CARDS {scene} blend {progress} smoke {expected.Length} trees {hot} vertices {vertices} bytes {cards.BufferBytes} painted {painted} differences {different}");
                    if ((scene=="cold")!=(painted==0) || different!=0)
                        throw new InvalidDataException("Unexpected field image");
                }
            }
            Object.DestroyImmediate(baseline);
            Object.DestroyImmediate(original);
            Object.DestroyImmediate(compact);
        }

        private static CommandBuffer Record(RenderTexture target,Material material,Mesh mesh,ComputeBuffer args)
        {
            var cmd=new CommandBuffer();
            cmd.SetRenderTarget(target);
            cmd.ClearRenderTarget(true,true,Color.clear);
            cmd.SetViewProjectionMatrices(Matrix4x4.Translate(new Vector3(-16,-6,-40)),
                GL.GetGPUProjectionMatrix(Matrix4x4.Ortho(-18,18,-11.25f,11.25f,.1f,80),true));
            if (mesh) cmd.DrawMesh(mesh,Matrix4x4.identity,material,0,0);
            else cmd.DrawProceduralIndirect(Matrix4x4.identity,material,0,MeshTopology.Triangles,args);
            return cmd;
        }

        private static Color32[] Draw(Material material,Mesh mesh,ComputeBuffer args)
        {
            const int w=640,h=400;
            var image=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
            var target=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var prior=RenderTexture.active;
            try
            {
                using var cmd=Record(target,material,mesh,args);
                Graphics.ExecuteCommandBuffer(cmd);
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,w,h),0,0);
                return image.GetPixels32();
            }
            finally
            {
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
            }
        }

        // Original four vertices and six indices per card, in tile order.
        private static Mesh MeshFor(int[] tiles,int[] heights)
        {
            int total=Smoke+200*tiles.Length;
            var points=new Vector3[4*total];
            var uv=new Vector2[4*total];
            var indices=new int[6*total];
            int[] triangle={0,1,2,0,2,3};
            for (int i=0;i<total;i++)
            {
                int tile=i<Smoke ? -1 : tiles[(i-Smoke)/200];
                int id=i<Smoke ? i : Smoke+tile*200+(i-Smoke)%200;
                for (int j=0;j<4;j++)
                {
                    points[4*i+j]=new Vector3(id,tile<0 ? 0 : heights[tile],0);
                    uv[4*i+j]=new Vector2(j==1 || j==2 ? 1 : -1,j>1 ? 1 : -1);
                }
                for (int j=0;j<6;j++) indices[6*i+j]=4*i+triangle[j];
            }
            return new Mesh { indexFormat=IndexFormat.UInt32,vertices=points,uv=uv,triangles=indices };
        }
    }
}
