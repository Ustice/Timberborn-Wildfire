using System;
using UnityEngine;

namespace Wildfire.Playground
{
    // Owns only the display buffer. There is no path back into combustion.
    public sealed class GroveDisplay : IDisposable
    {
        private readonly ComputeShader shader;
        private readonly int kernel;
        public int Scale { get; }
        public ComputeBuffer Field { get; }

        public GroveDisplay(ComputeShader source, int scale)
        {
            if (scale < 2 || scale > GroveVolume.Scale) throw new ArgumentOutOfRangeException(nameof(scale));
            Scale = scale;
            shader = UnityEngine.Object.Instantiate(source);
            try
            {
                kernel = shader.FindKernel("Resample");
                if (kernel < 0 || !shader.IsSupported(kernel)) throw new NotSupportedException("Grove display");
                Field = new ComputeBuffer(16*12*8*scale*scale*scale,8);
                shader.SetInt("Scale",scale);
                shader.SetBuffer(kernel,"Display",Field);
            }
            catch { Dispose(); throw; }
        }

        public void Refresh(GroveVolume grove)
        {
            // Keep the visible window at the original stand elevation even
            // when the solver has extra layers below the nominal surface.
            if (grove.Extent.Columns!=16 || grove.Extent.Rows!=8)
                throw new ArgumentException("Expected a 16 by 8 display window");
            int layers=grove.Gas.count/(64*32);
            if (layers<48) throw new ArgumentException("Display needs the fixed gameplay resolution");
            shader.SetInt("SourceLayers",layers);
            shader.SetBuffer(kernel,"Gas",grove.Gas);
            shader.Dispatch(kernel,4*Scale,3*Scale,2*Scale);
        }

        public void Dispose()
        {
            Field?.Dispose();
            if (Application.isPlaying) UnityEngine.Object.Destroy(shader);
            else UnityEngine.Object.DestroyImmediate(shader);
        }
    }
}
