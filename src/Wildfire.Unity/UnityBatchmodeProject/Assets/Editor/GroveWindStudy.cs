using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Playground
{
    public static class GroveWindStudy
    {
        public static void Run()
        {
            var air=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Atmosphere.compute");
            var exchange=AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/Grove.compute");
            var gas=new Vector2[64*48*32];
            var water=new double[GroveFuel.Count];
            var calm=Drift(Vector2.zero);
            foreach (var direction in new[]{Vector2.left,Vector2.right,Vector2.up,Vector2.down,
                new Vector2(.6f,-.8f),new Vector2(-.8f,.6f)})
            {
                var shift=Drift(direction*.85f)-calm;
                float down=Vector2.Dot(shift,direction);
                float across=Mathf.Abs(shift.x*direction.y-shift.y*direction.x);
                Debug.Log(FormattableString.Invariant($"WIND {direction.x:R} {direction.y:R} down={down:F4} across={across:F4}"));
                if (!(down>.25f && across<.2f)) throw new InvalidDataException("Unexpected plume direction");
            }

            Vector2 Drift(Vector2 wind)
            {
                using var volume=GroveVolume.WithWind(air,exchange);
                volume.Fuel.Plant(8,4);
                for (int i=0;i<160;i++) volume.Step(water,wind,i==40 ? 72 : -1);
                volume.Gas.GetData(gas);
                double x=0,z=0,mass=0;
                for (int i=0;i<gas.Length;i++)
                {
                    var v=gas[i];
                    if (v.x<0 || v.y<0 || !float.IsFinite(v.x) || !float.IsFinite(v.y))
                        throw new InvalidDataException("Invalid smoke or temperature");
                    x+=v.x*((i%64)+.5);
                    z+=v.x*((i/(64*48))+.5);
                    mass+=v.x;
                }
                if (!(mass>0)) throw new InvalidDataException("Missing smoke");
                return new Vector2((float)(x/mass/4),(float)(z/mass/4));
            }
        }
    }
}
