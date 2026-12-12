using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Wildfire.Research;

// Replay inputs only. The game's weather, water, inventory and clocks remain live.
internal sealed class GroveWind
{
    private readonly (Vector2 Direction, float Strength)[] samples;

    public GroveWind(string path,int start)
    {
        var lines=File.ReadAllLines(path);
        if (lines.Length!=1201 || start<0 || start>700)
            throw new InvalidDataException("Expected twelve minutes of wind and a complete five-minute window");
        samples=new (Vector2,float)[1200-start];
        for (int n=0;n<samples.Length;n++)
        {
            var row=lines[n+start+1].Split(',');
            float Read(int i) => float.Parse(row[i],CultureInfo.InvariantCulture);
            if (row.Length!=10 || int.Parse(row[0],CultureInfo.InvariantCulture)!=(start+n+1)*4)
                throw new InvalidDataException("Missing or misaligned wind sample");
            var d=new Vector2(Read(1),Read(2));
            float strength=Read(3);
            // Materialize the same single-precision vector used by the fire.
            // Some Mono builds keep scalar products in wider registers.
            var flow=new Vector2(d.x,-d.y)*strength;
            if (!float.IsFinite(d.x) || !float.IsFinite(d.y) || !float.IsFinite(strength) ||
                strength<0 || flow.x!=Read(4) || flow.y!=Read(5))
                throw new InvalidDataException($"Wind conversion mismatch at {row[0]}, got {flow.x:R},{flow.y:R} expected {row[4]},{row[5]}");
            samples[n]=(d,strength);
        }
    }

    public (Vector2 Direction,float Strength) At(int step)
    {
        if (step%4!=0) throw new InvalidDataException("Unexpected exchange interval");
        return samples[step/4];
    }
}
