using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Wildfire.Playground
{
    // Vertical section at the probe's two sample heights. Depth is column-relative.
    internal readonly struct WaterSlice
    {
        public readonly int Floor, Ceiling;
        public readonly float Depth, Taint;

        public WaterSlice(int floor, int ceiling, float depth, float taint)
        {
            if (floor >= ceiling || !(depth >= 0 && depth < float.PositiveInfinity) || !(taint >= 0 && taint <= 1))
                throw new InvalidDataException("Invalid water column.");
            Floor = floor;
            Ceiling = ceiling;
            Depth = depth;
            Taint = taint;
        }

        public float Contact(int z) => z < Floor || z >= Ceiling ? 0 : Math.Clamp(Depth - (z - Floor), 0, 1);
    }

    internal sealed class ChannelReplay
    {
        internal sealed class Frame
        {
            public int Tick;
            public WaterSlice Low, High;
            public float WindX, WindZ;
            public bool GeometryChanged;
        }

        public readonly Frame[] Frames;
        public int Index { get; private set; }
        public Frame Current => Frames[Index];
        public bool Playing { get; private set; }
        public void Seek(int index)
        {
            Index = Math.Clamp(index, 0, Frames.Length - 1);
            Playing = false;
        }
        public void Play() => Playing = Index + 1 < Frames.Length;
        public void Advance()
        {
            if (!Playing) return;
            Index++;
            Play();
        }

        public ChannelReplay(IEnumerable<string> lines)
        {
            var result = new List<Frame>();
            foreach (string line in lines.Where(l => l.StartsWith("W85 ", StringComparison.Ordinal)))
            {
                var f = line.Substring(4).Split(',');
                int I(int i) => int.Parse(f[i], CultureInfo.InvariantCulture);
                float F(int i) => float.Parse(f[i], CultureInfo.InvariantCulture);
                bool B(int i) => bool.Parse(f[i]);
                if (f.Length != 21 || I(0) != result.Count + 1 || !B(1) || B(2) || I(4) <= 0 || I(5) != 0)
                    throw new InvalidDataException("Missing or inconsistent W85 sample.");
                WaterSlice Read(int i, int z)
                {
                    var slice = new WaterSlice(I(i), I(i+1), F(i+2), F(i+3));
                    if (!B(i+5) || z < slice.Floor || z >= slice.Ceiling || B(i+4) != (slice.Contact(z) > 0))
                        throw new InvalidDataException($"Invalid contact at tick {f[0]}, height {z}.");
                    return slice;
                }
                result.Add(new Frame {
                    Tick = I(0), GeometryChanged = B(3), Low = Read(6, 4), High = Read(12, 6),
                    WindX = F(18) * F(20), WindZ = -F(19) * F(20)
                });
            }
            if (result.Count == 0) throw new InvalidDataException("No W85 readings found.");
            Frames = result.ToArray();
        }
    }
}
