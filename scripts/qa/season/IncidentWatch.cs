using System;
using System.IO;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Private playtest only. Never direct the wind, choose a source or apply fire.
internal sealed class IncidentWatch(FireSafetyField field, CameraService camera, int start)
{
    private static readonly MethodInfo Read = typeof(FireSafetyField).GetMethod("TryObserve",
        BindingFlags.Instance | BindingFlags.NonPublic);
    // Keep the full trace private. A comparison can then follow any cell a
    // volunteer actually reached, including the same cell in the control.
    // A resumed Warden trip needs the impact trace without changing its wind.
    private readonly string trace = File.Exists(Path.Combine(GroveDrill.Directory, "hold-wind"))
        || File.Exists(Path.Combine(GroveDrill.Directory, "foam-reload"))
        ? Path.Combine(GroveDrill.Directory, "fire-cells.bin") : null;
    private ushort[] previous;
    private long seen = -1;
    private int? first;
    private readonly FireZoomWatch zoom = File.Exists(Path.Combine(GroveDrill.Directory, "fire-zoom"))
        ? new FireZoomWatch(camera) : null;
    private readonly int? repeatDelay = File.Exists(Path.Combine(GroveDrill.Directory, "repeat-bell"))
        ? int.Parse(File.ReadAllText(Path.Combine(GroveDrill.Directory, "repeat-bell"))) : null;
    public long? NextPine { get; private set; }
    private readonly bool bridge = File.Exists(Path.Combine(GroveDrill.Directory, "hill-bridge"));
    private readonly bool groveBurn = File.Exists(Path.Combine(GroveDrill.Directory, "grove-burn"));
    private readonly bool watch = File.Exists(Path.Combine(GroveDrill.Directory, "bell-watch"));
    private bool catchSpread = File.Exists(Path.Combine(GroveDrill.Directory, "bell-spread"));
    private readonly bool paired = File.Exists(Path.Combine(GroveDrill.Directory, "repeat-grove"));
    // At 3x a single rendered frame can hide the field just before a spray.
    private readonly bool wardenPair = File.Exists(Path.Combine(GroveDrill.Directory, "warden-pair"));
    private readonly bool measureSprays = File.Exists(Path.Combine(GroveDrill.Directory, "warden-foam"))
        || File.Exists(Path.Combine(GroveDrill.Directory, "foam-reload"));

    internal static FireFieldObservation ReadField(FireSafetyField field)
    {
        object[] args = { null };
        if (!(bool)Read.Invoke(field, args)) throw new InvalidDataException("No incident field");
        return (FireFieldObservation)args[0];
    }

    // The day boundary can coincide with a new fire step. Record it
    // without scheduling another checkpoint, camera move or speed change.
    public void FinishTrace()
    {
        if (trace != null) ObserveRevision();
    }

    private (long Tick, int Origin, int Flames, FireFieldObservation Field)? ObserveRevision()
    {
        if (field.Revision == seen) return null;
        seen = field.Revision;
        long tick = start + seen;
        var data = ReadField(field);
        if (trace != null && (!watch || tick >= 16320))
        {
            RecordCells(tick, data);
            if (start == 16320 || watch && bridge) ObserveHill(tick, data);
        }
        int flames = 0, smoke = 0, ash = 0, heat = 0, origin = -1;
        for (int i = 0; i < data.Cells.Count; i++)
        {
            ushort cell = data.Cells[i];
            uint transport = data.TransportFields[i];
            if (cell >> 13 != 0)
            {
                if (origin < 0) origin = i;
                flames++;
            }
            heat = Math.Max(heat, (cell >> 4) & 15);
            smoke += (int)(transport >> 3) & 7;
            ash += (int)(transport >> 9) & 7;
        }
        Debug.Log($"INCIDENT tick={tick} flames={flames} heat={heat} smoke={smoke} ash={ash} first_cell={origin}");
        return (tick, origin, flames, data);
    }

    public void Sample(Action<string> save, SpeedManager speed)
    {
        if (first.HasValue) zoom?.Observe();
        if (ObserveRevision() is not { } sample) return;
        var (tick, origin, flames, data) = sample;
        if (origin >= 0 && !first.HasValue)
        {
            first = checked((int)tick);
            int plane = data.Width * data.Height;
            var center = new Vector3(origin % data.Width + .5f, origin / plane + .5f, origin % plane / data.Width + .5f);
            camera.RestoreState(new CameraState(center, -2.1f, 12, 46));
        }
        if (first is not { } ignition) return;
        long age = tick - ignition;
        // Capture the first wet pine alongside a still-burning neighbour.
        // The save itself tells us whether the next worker has already turned.
        if (catchSpread && age is > 10 and < 40 && flames > 0 &&
            (data.Cells[11184] >> 13) == 0 && (data.Cells[11184] & 0xc00) != 0)
        {
            catchSpread = false;
            save("handoff");
            speed.ChangeSpeed(1);
        }
        if (repeatDelay.HasValue && flames == 0) NextPine ??= tick + repeatDelay.Value;
        if (tick == NextPine)
        {
            save("recall");
            speed.ChangeSpeed(3);
        }
        // At 3× the first frame after a reload can skip over the first fire
        // step. Stay at ordinary speed until the measured window is over.
        // A slow verification frame can advance two fire steps before the
        // observer runs. Approach the later grove checkpoints at normal speed
        // so the save always names the exact observed tick.
        if ((groveBurn || watch) && speed.CurrentSpeed == 3 &&
            age is >= 36 and < 40 or >= 96 and < 100 or >= 196 and < 200 or >= 346 and < 350)
            speed.ChangeSpeed(1);
        int normalSpeedSteps = paired || watch || wardenPair || measureSprays ? 100 : 20;
        bool checkpoint = age is 0 or 10 or 40 or 100 or 200 or 350;
        // The Warden can land the first hit before the regular age-10 save.
        if (wardenPair && age == 3)
        {
            save("approach");
            speed.ChangeSpeed(1);
        }
        if (checkpoint)
        {
            save($"fire-{tick}");
            speed.ChangeSpeed(age < normalSpeedSteps ? 1 : 3);
        }
        else if (age == normalSpeedSteps) speed.ChangeSpeed(3);
        // Saves and simulation traces always have the same sampling policy.
        // Dense stills are only needed for visual review.
        bool capture = checkpoint;
#if WILDFIRE_INCIDENT_FILM
        capture |= bridge && !repeatDelay.HasValue
            ? age <= 23 || age is 40 or 100
            : age < 80 || (age < 200 && age % 3 == 0) || age % 12 == 0;
#endif
        if (capture)
            FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, $"fire-{tick}.png"));
    }

    // Both copies sample the same line at the height of the proposed deck.
    // Report heat, smoke and contamination separately so the cause is testable.
    private static void ObserveHill(long tick, FireFieldObservation data)
    {
        if (data.Width != 50 || data.Height != 50 || data.Depth != 33)
            throw new InvalidDataException("Unexpected hillside");
        var cells = new System.Text.StringBuilder();
        for (int x = 28; x <= 33; x++)
        for (int z = 5; z <= 6; z++)
        {
            int i = x + data.Width * (27 + data.Height * z);
            cells.Append(' ').Append(data.Cells[i]).Append('/').Append(data.TransportFields[i]);
        }
        Debug.Log($"HILL_AIR {tick}{cells}");
    }

    private void RecordCells(long tick, FireFieldObservation field)
    {
        var mode = previous == null ? FileMode.CreateNew : FileMode.Append;
        previous ??= new ushort[field.Cells.Count];
        using var writer = new BinaryWriter(new FileStream(trace, mode, FileAccess.Write));
        writer.Write(tick);
        for (int index = 0; index < previous.Length; index++)
        {
            ushort word = field.Cells[index];
            if (previous[index] == word) continue;
            writer.Write(index);
            writer.Write(word);
            previous[index] = word;
        }
        writer.Write(-1);
    }
}
