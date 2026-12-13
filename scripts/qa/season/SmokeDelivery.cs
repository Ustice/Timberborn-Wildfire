using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.TimeSystem;
using Timberborn.WalkingSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Supply a controlled plume to the runtime observation only, never the GPU
// or save. Workers, navigation, ash stock, orders and delivery all run normally.
internal sealed class SmokeDelivery
{
    private const int Tile = 286272; // (64,60,17) at head height on the direct path
    private readonly string mode;
    private readonly List<string> trace = new();
    private FertilizerSatchel carrier;
    private bool halfway, blocked;

    public static bool Supports(string value) => value is "delivery" or "light" or "drift" or "sweep"
        or "barrier" or "detour" or "resume" or "drift-resume";

    private Walker walker;
    private readonly Plume plume;

    public SmokeDelivery(TimberbornFireRuntime runtime, string mode)
    {
        this.mode = mode;
        halfway = mode is "resume" or "drift-resume";
        var member = typeof(TimberbornFireRuntime).GetField("_observedTransportReader",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (member?.GetValue(runtime) is not ITimberbornTransportFieldReader reader)
            throw new InvalidDataException("No transport reader");
        plume = new Plume(reader, mode);
        member.SetValue(runtime, plume);
    }

    private sealed class Plume(ITimberbornTransportFieldReader reader, string mode) : ITimberbornTransportFieldReader
    {
        public int Samples { get; private set; }
        public IReadOnlyList<uint> ReadTransportFields()
        {
            var copy = reader.ReadTransportFields().ToArray();
            if (copy.Length != 128*128*33 || copy[Tile] != 0) throw new InvalidDataException("Unexpected plume site");
            Samples++;
            // One step east until the loaded worker has committed to the main road.
            int cell = mode switch
            {
                "drift" when Samples is < 8 or > 11 => Tile + 1,
                "drift-resume" when Samples > 1 => Tile + 1, // Reload just after step 10.
                "sweep" when Samples < 8 => Tile + 1,
                "sweep" when Samples >= 10 => Tile - 1,
                _ => Tile
            };
            if (copy[cell] != 0) throw new InvalidDataException("Unexpected drift site");
            var smoke = new WildfireTransportFieldState(0, (byte)(mode == "light" ? 2 : 3), 0, 0, 0, false).Pack();
            if (mode == "barrier")
            {
                if (Samples is >= 8 and <= 14)
                    for (int i = Tile - 6; i <= Tile + 6; ++i)
                    {
                        if (copy[i] != 0) throw new InvalidDataException("Unexpected crossing");
                        copy[i] = smoke;
                    }
            }
            else if (mode != "delivery") copy[cell] = smoke;
            Debug.Log($"FARM_AIR {Samples} {cell} {copy[cell]}");
            return copy;
        }
    }

    private void OnPath(object sender, StartedNewPathEventArgs args) => CapturePath();

    private void CapturePath()
    {
        if (walker.PathCorners.Count == 0) return;
        var path = walker.PathCorners.Select(c => c.Position).Prepend(carrier.Transform.position);
        Debug.Log("FARM_PATH " + string.Join(" ", path.Select(p => FormattableString.Invariant($"{p.x:R},{p.z:R},{p.y:R}"))));
    }

    public bool Observe(FertilizerSatchel[] satchels, bool pending, long revision,
        Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (revision >= 48) throw new InvalidDataException("No delivery after 48 steps");
        var loaded = satchels.SingleOrDefault(s => s && s.Loaded);
        if (!carrier && loaded)
        {
            carrier = loaded;
            walker = carrier.GetComponent<Walker>();
            walker.StartedNewPath += OnPath;
            CapturePath();
            checkpoint("satchel");
            speed.ChangeSpeed(1);
        }
        if (!carrier) return false;
        if (pending && carrier != loaded) throw new InvalidDataException("Cargo changed before delivery");
        var p = carrier.Transform.position;
        string line = FormattableString.Invariant($"{revision},{p.x:R},{p.z:R},{p.y:R}");
        if (trace.Count == 0 || trace[trace.Count-1] != line)
        {
            trace.Add(line);
            Debug.Log("FARMER " + line);
        }
        if (mode == "barrier" && !blocked && revision == 10)
        {
            blocked = true;
            checkpoint("blocked");
            speed.ChangeSpeed(1);
        }
        if (!halfway && p.z < 61.5f)
        {
            halfway = true;
            checkpoint("crossing");
            speed.ChangeSpeed(1);
        }
        if (pending) return false;
        walker.StartedNewPath -= OnPath;
        checkpoint("applied");
        File.WriteAllLines(Path.Combine(GroveDrill.Directory, "walk.csv"), trace);
        Debug.Log($"FARMER delivered mode={mode} observations={plume.Samples}");
        quit();
        return true;
    }
}
