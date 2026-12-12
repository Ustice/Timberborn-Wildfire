#nullable enable
using System;
using System.IO;

namespace Wildfire.Research;

// Read the fixture once before moving the camera, editing the map or
// withdrawing water. All step counts here are solver steps.
internal sealed class GroveTrial
{
    internal bool Patch { get; }
    internal bool Mortality { get; }
    internal bool NativeWind { get; }
    internal bool NativePines { get; }
    internal bool Interactive { get; }
    internal bool Record { get; }
    internal bool Spill { get; }
    internal bool ExportScars { get; }
    internal bool ExportAftermath { get; }
    internal bool ExportCheckpoint { get; }
    internal string? Reserve { get; }
    internal int Pace { get; }
    internal int Checkpoint { get; }
    internal int Ignition { get; }
    internal int Release { get; }
    internal int DrainDelay { get; }=480;
    internal int FinalStep => Patch ? 4800 : 2400;

    internal GroveTrial(string path, string? release, bool resuming, bool repeat)
    {
        bool Has(string name) => File.Exists(Path.Combine(path,name));
        Patch=Has("living-patch");
        Mortality=Has("apply-mortality");
        NativeWind=Has("native-wind");
        NativePines=Patch || Has("native-pines");
        Interactive=Has("interactive");
        Record=Has("record");
        Spill=Has("patch-spill");
        ExportAftermath=Has("export-aftermath");
        ExportScars=Has("export-scars");
        ExportCheckpoint=Has("export-checkpoint");
        Pace=Has("paced") ? 6 : 1;
        Ignition=repeat ? 23 : 67;
        Release=release switch
        {
            "early" => 144,
            "late" => 312,
            null => 0,
            _ => throw new InvalidDataException("Expected early or late for GROVE_RELEASE")
        };
        if (Pace==6 && Record) throw new InvalidDataException("Pacing benchmark requires an unrecorded run");
        if (Has("checkpoint"))
        {
            if (Pace!=6 || Release!=0) throw new InvalidDataException("Checkpoint needs the paced dry fixture");
            Checkpoint=312;
        }
        if (resuming && (Pace!=6 || Release!=0))
            throw new InvalidDataException("A saved paced grove needs the dry paced fixture");
        if (!Patch && (Mortality || NativeWind))
            throw new InvalidDataException("Mortality and native wind require the living patch");
        if (Patch && (Release!=0 || Checkpoint!=0 || resuming))
            throw new InvalidDataException("Living patch needs a fresh run without GROVE_RELEASE or checkpoint");
        bool channel=Has("patch-channel");
        if (channel && Spill) throw new InvalidDataException("Choose one water treatment");
        if (channel || Spill)
        {
            if (!Patch || Pace!=1) throw new InvalidDataException("Expected fast living patch");
            Release=960;
        }
        if (Has("gate.csv"))
        {
            if (!channel) throw new InvalidDataException("Gate replay needs patch-channel");
            (Release,DrainDelay)=Gate(File.ReadAllText(Path.Combine(path,"gate.csv")));
        }
        if (Has("tank-reserve"))
        {
            if ((!channel && !Interactive) || !Mortality)
                throw new InvalidDataException("Expected a living flood trial with mortality");
            Reserve=Path.Combine(path,"tank-reserve");
        }
        if (Interactive && (!Mortality || Release!=0 || Pace!=1))
            throw new InvalidDataException("Interactive trial needs a fast living patch with mortality and no water markers");
        if (repeat && (!Mortality || Release!=0 || Pace!=1 || Interactive || !ExportScars || !ExportAftermath))
            throw new InvalidDataException("Expected a dry living patch and damage export for second fire");
    }

    private static (int,int) Gate(string text)
    {
        var times=text.Trim().Split(',');
        if (times.Length!=2 || !int.TryParse(times[0],out int start) ||
            !int.TryParse(times[1],out int delay) ||
            start<24 || start>=4800 || start%24!=0 ||
            delay<0 || delay%24!=0 || delay>4800-start)
            throw new InvalidDataException("Expected release step and drain delay in multiples of 24. Zero delay keeps the outlet shut.");
        return (start,delay);
    }
}
