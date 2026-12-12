using System;
using UnityEngine;

namespace Wildfire.Playground
{
    // Preserve the order of the original cards, including holes in the
    // forest. Only the two snapshots bounding the current frame matter.
    public sealed class GroveCards : IDisposable
    {
        private readonly ComputeShader cull;
        private readonly int count, pack, groups;
        private readonly ComputeBuffer counts, active;
        private readonly Vector2Int[] trees;
        public ComputeBuffer Visible { get; }
        public ComputeBuffer Args { get; }
        public int ActiveTrees { get; private set; }
        public int BufferBytes => (groups+Visible.count+4)*4+active.count*8;

        public GroveCards(ComputeShader source,ComputeBuffer history,int capacity,Material material)
        {
            if (history.count%128!=0 || history.count>0xffffff || history.stride!=8 || capacity<=0)
                throw new ArgumentException("Expected complete groups of 128 smoke pairs");
            groups=history.count/128;
            trees=new Vector2Int[capacity];
            cull=UnityEngine.Object.Instantiate(source);
            try
            {
                count=cull.FindKernel("CountCards");
                pack=cull.FindKernel("PackCards");
                if (!cull.IsSupported(count) || !cull.IsSupported(pack))
                    throw new NotSupportedException("Field culling kernels");
                counts=new ComputeBuffer(groups,4);
                active=new ComputeBuffer(capacity,8);
                Visible=new ComputeBuffer(history.count+1,4);
                Args=new ComputeBuffer(4,4,ComputeBufferType.IndirectArguments);
                foreach (int k in new[]{count,pack})
                {
                    cull.SetBuffer(k,"History",history);
                    cull.SetBuffer(k,"Counts",counts);
                }
                cull.SetInt("Groups",groups);
                cull.SetBuffer(pack,"Visible",Visible);
                cull.SetBuffer(pack,"DrawArgs",Args);
                material.SetBuffer("Active",active);
                material.SetBuffer("Visible",Visible);
            }
            catch { Dispose(); throw; }
        }

        public void Update(ReadOnlySpan<Vector2> rates,ReadOnlySpan<int> rises)
        {
            if (rates.Length!=trees.Length || rises.Length!=trees.Length)
                throw new ArgumentException("Expected one elevation and rate pair per tile");
            int used=0;
            for (int i=0;i<trees.Length;i++)
                if (rates[i].x>0 || rates[i].y>0)
                    trees[used++]=new Vector2Int(i,rises[i]);
            if (used!=0) active.SetData(trees,0,0,used);
            ActiveTrees=used;
            cull.SetInt("Flames",used);
            cull.Dispatch(count,groups,1,1);
            cull.Dispatch(pack,groups,1,1);
        }

        public void Dispose()
        {
            counts?.Dispose();
            active?.Dispose();
            Visible?.Dispose();
            Args?.Dispose();
            if (Application.isPlaying) UnityEngine.Object.Destroy(cull);
            else UnityEngine.Object.DestroyImmediate(cull);
        }
    }
}
