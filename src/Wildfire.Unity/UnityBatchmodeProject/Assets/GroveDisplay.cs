using System;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    // Owns only the display buffer. There is no path back into combustion.
    public sealed class GroveDisplay : IDisposable
    {
        private readonly ComputeShader shader;
        private readonly int kernel;
        public int Scale { get; }
        public ComputeBuffer Field { get; }

        private readonly GroveExtent extent;

        public GroveDisplay(ComputeShader source, int scale) : this(source,scale,GroveExtent.Standard) {}

        public GroveDisplay(ComputeShader source, int scale, GroveExtent extent)
        {
            if (extent.Columns%4!=0 || extent.Rows%4!=0) throw new ArgumentException("Incomplete display groups");
            this.extent=extent;
            if (scale < 2 || scale > GroveVolume.Scale) throw new ArgumentOutOfRangeException(nameof(scale));
            Scale = scale;
            shader = UnityEngine.Object.Instantiate(source);
            try
            {
                kernel = shader.FindKernel("Resample");
                if (kernel < 0 || !shader.IsSupported(kernel)) throw new NotSupportedException("Grove display");
                Field = new ComputeBuffer(checked(extent.Count*12*scale*scale*scale),8);
                shader.SetInt("Scale",scale);
                shader.SetInt("Columns",extent.Columns);
                shader.SetBuffer(kernel,"Display",Field);
            }
            catch { Dispose(); throw; }
        }

        public void Refresh(GroveVolume grove)
        {
            // Keep the visible window at the original stand elevation even
            // when the solver has extra layers below the nominal surface.
            if (grove.Extent.Columns!=extent.Columns || grove.Extent.Rows!=extent.Rows)
                throw new ArgumentException("Display and grove must share a footprint");
            int layers=grove.Gas.count/(extent.Count*GroveVolume.Scale*GroveVolume.Scale);
            if (layers<48) throw new ArgumentException("Display needs the fixed gameplay resolution");
            shader.SetInt("SourceLayers",layers);
            shader.SetBuffer(kernel,"Gas",grove.Gas);
            shader.Dispatch(kernel,extent.Columns/4*Scale,3*Scale,extent.Rows/4*Scale);
        }

        public void Dispose()
        {
            Field?.Dispose();
            if (Application.isPlaying) UnityEngine.Object.Destroy(shader);
            else UnityEngine.Object.DestroyImmediate(shader);
        }
    }
}
