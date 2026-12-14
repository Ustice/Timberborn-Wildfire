using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Private navigation observation. Never change the GPU field, the save or a worker.
internal sealed class BellHaze(ITimberbornTransportFieldReader reader, FireSafetyField field,
    FireBellStation bell, Vector3 door) : ITimberbornTransportFieldReader
{
    private long previous = -1;

    public static BellHaze Install(TimberbornFireRuntime runtime, FireSafetyField field, FireBellStation bell)
    {
        var member = typeof(TimberbornFireRuntime).GetField("_observedTransportReader",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (member?.GetValue(runtime) is not ITimberbornTransportFieldReader reader)
            throw new InvalidDataException("No transport reader");
        var test = new BellHaze(reader, field, bell, bell.Access.Accesses[0]);
        member.SetValue(runtime, test);
        return test;
    }

    public IReadOnlyList<uint> ReadTransportFields()
    {
        var air = reader.ReadTransportFields();
        long step = field.Revision;
        if (step < 1 || step > 9) return air;
        if (air.Count != 50*50*33) throw new InvalidDataException("Unexpected district size");
        var copy = air.ToArray();
        void Cover(int x, int y, int z)
        {
            int i = x + 50*y + 2500*z;
            copy[i] |= 3u << 3;
        }
        Cover(Mathf.FloorToInt(door.x), Mathf.FloorToInt(door.z), Mathf.FloorToInt(door.y) + 1);
        if (step <= 3)
            for (int x = 32; x <= 36; ++x)
            for (int y = 21; y <= 25; ++y)
            for (int z = 2; z <= 5; ++z)
                Cover(x, y, z);
        return copy;
    }

    public void Observe(long tick)
    {
        long step = field.Revision;
        if (step == previous || step > 10) return;
        previous = step;
        Debug.Log($"BELL_HAZE {tick} keeper={bell.HasKeeper} doorSafe={field.SafePosition(door)}");
    }
}
