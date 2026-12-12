#nullable enable
using System;
using System.IO;
using System.Linq;
using Wildfire.Core;

namespace Wildfire.Research;

// Read the fixture once before moving the camera, editing the map or
// withdrawing water. All step counts here are solver steps.
internal sealed class GroveTrial
{
    internal static bool HasOneDrillMode(string path)
    {
        int modes=0;
        foreach (string marker in new[]{"plan-break","plan-pond","follow-burn","follow-crew","irrigation","recover-log","runner"})
            if (File.Exists(Path.Combine(path,marker))) modes++;
        return modes==1;
    }

    internal bool Patch { get; }
    internal bool Mortality { get; }
    internal bool NativeWind { get; }
    internal bool NativePines { get; }
    internal bool Interactive { get; }
    internal bool Record { get; }
    internal bool Trace { get; }
    internal bool TraceRoots { get; }
    internal bool RootWater { get; }
    internal bool Irrigation { get; }
    internal bool Runner { get; }
    internal bool Demand { get; }
    internal bool Demolition { get; }
    internal bool Outage { get; }
    internal bool OutageDelivery { get; }
    internal bool Recall { get; }
    internal bool Front { get; }
    internal bool Backup { get; }
    internal bool Shift { get; }
    internal bool Interrupt { get; }
    internal bool Busy { get; }
    internal bool Pair { get; }
    internal bool Detour { get; }
    internal const int BucketStep=220;
    internal bool SaveBucket { get; }
    internal bool ResumeBucket { get; }
    internal bool Watch { get; }
    internal bool WatchFilm { get; }
    internal bool PlanPond { get; }
    internal bool Planning => PlanBreak || PlanPond;
    internal bool ProfileExchange { get; }
    internal bool Relief { get; }
    internal bool RidgePines { get; }
    internal static readonly GroveExtent ForestExtent=new(32,16);
    internal bool Forest { get; }

    // Keep the same fixture tile numbers in the trial inputs. The larger
    // domain starts eight tiles farther west and two tiles farther south.
    internal static int ForestIndex(int tile) => 8+tile%16+(2+tile/16)*ForestExtent.Columns;
    internal int[]? ClearTiles { get; private set; }
    internal bool PlanBreak { get; }
    internal bool PlanIgnition { get; }
    internal bool FollowBurn { get; }
    internal bool FollowCrew { get; }
    internal bool Continuing => FollowBurn || FollowCrew;
    internal const string DryCrewPlan="dry-pond-v1";
    internal int Harvested { get; private set; }=-1;

    internal void RestoreBurnPlan(string? plan)
    {
        if (FollowCrew && plan==DryCrewPlan) return;
        if (!FollowBurn || plan==null) throw new InvalidDataException("Missing controlled burn");
        Harvested=plan switch
        {
            "240,142" => ForestIndex(38),
            "240,111" => ForestIndex(23),
            "240,-1" => -1,
            _ => throw new InvalidDataException("Expected late ignition and a single cut or no cut")
        };
        SparkStep=240;
    }

    internal int WindStep(int tick) => Continuing ? Math.Min(tick,IncidentStep-4) : tick;
    internal int SparkStep { get; private set; }=40;
    internal void SetLateIgnition(bool late)
    {
        if (!PlanIgnition || ClearTiles!=null) throw new InvalidOperationException("Ignition time is fixed");
        SparkStep=late ? 240 : 40;
    }
    internal string EncodeBurnPlan()
    {
        if (FollowCrew) return DryCrewPlan;
        if (FollowBurn) return FormattableString.Invariant($"{SparkStep},{Harvested}");
        if (!PlanIgnition || ClearTiles==null) throw new InvalidOperationException("Missing burn plan");
        int tile=ClearTiles.Length==0 ? -1 : ClearTiles[0];
        return FormattableString.Invariant($"{SparkStep},{tile}");
    }
    internal int? PreparationTicks { get; }
    internal void SubmitClearing(string selection)
    {
        if (!PlanBreak || ClearTiles!=null) throw new InvalidOperationException("No open clearing plan");
        if (selection is not ("none" or "north" or "east")) throw new InvalidDataException("Unsupported single-tree plan");
        var tiles=selection=="none" ? Array.Empty<int>() : ParseClearing(selection);
        ClearTiles=Forest ? Array.ConvertAll(tiles,ForestIndex) : tiles;
    }

    private static int[] ParseClearing(string name) => name switch
    {
        "east" => new[]{23},
        "north" => new[]{38},
        "corner" => new[]{23,38},
        "line" => new[]{23,24},
        _ => throw new InvalidDataException("Unknown cutting plan")
    };
    internal bool Ash { get; }
    internal bool? BadwaterPool { get; }
    internal bool TagSpark { get; }
    internal bool Film { get; }
    internal bool RidgeFilm { get; }
    internal bool ForestFilm { get; }
    internal PondRoutes? Routes { get; }
    internal bool PondFilm { get; }
    internal bool CaptureFrame(int step) =>
        Watch && Front ? step is 184 or 548 or 560 or 576 or 604 or 624 or 628 or 632 or 644 or 664 or 684 or 712 or 740 or 780 or 840 or 1000 :
        Watch && Demand ? step is 180 or 196 or 204 or 208 or 212 or 216 or 224 or 236 or 248 or 268 or 292 or 316 or 340 or 380 or 416 or 840 :
        Watch && Outage ? step is 176 or 196 or 224 or 236 or 244 or 260 or 276 or 284 or 304 or 332 or 352 or 364 or 388 or 424 or 460 or 480 or 492 or 496 or 504 or 520 or 640 or 800 :
        Shift && step>=1600 ? step is 1604 or 1620 or 1640 or 1680 or 1700 or 1740 or 1780 or 1820 or 1880 or 1940 or 2000 or 2400 :
        Shift && step>=1200 ? step is 1204 or 1220 or 1260 or 1300 or 1340 or 1380 or 1420 or 1460 or 1500 :
        Watch && Backup ? step is 200 or 220 or 236 or 264 or 292 or 312 or 340 or 364 or 388 or 412 or 440 or 460 or 480 or 500 or 520 or 560 or 600 or 808 :
        Watch && Pair ? step is 44 or 48 or 52 or 56 or 68 or 80 or 112 or 140 or 160 or 172 or 180 or 196 or 480 :
        WatchFilm ? step>=4 && step<=800 && step%4==0 :
        PondFilm ? step>=4 && step<=3200 && (step<=400 ? step%4==0 : step%16==0) :
        ForestFilm ? step>=16 && step<=3200 && step%16==0 :
        RidgeFilm ? step>=48 && step<=1640 && step%8==0 : Film && FilmStep(step);
    // One frame per host tick for the arrival, then every other tick
    // while the fires take different paths. Times are solver steps.
    internal static bool FilmStep(int step) =>
        step>=680 && step<=1280 && step%4==0 ||
        step>=2000 && step<=2880 && step%8==0;
    internal bool Fell { get; }
    internal bool WaitForCooling { get; }
    internal bool Traffic { get; }
    internal bool Spill { get; }
    internal bool ExportScars { get; }
    internal bool ExportAftermath { get; }
    internal bool ExportCheckpoint { get; }
    internal string? Reserve { get; }
    internal int OffsetTicks { get; }
    internal string? Recording { get; }
    internal bool SaveIncident { get; }
    internal int IncidentStep => ResumeBucket ? BucketStep : FollowBurn ? 3400 : FollowCrew ? 3200 : Forest ? 1408 : Sensor ? 1012 : 2000;
    internal bool Sensor { get; }
    internal BucketPlan? Buckets { get; }
    internal int Pace { get; }
    internal int Checkpoint { get; }
    internal int Ignition { get; }
    internal int Release { get; }
    internal int DrainDelay { get; }=480;
    internal int FinalStep => Continuing ? 6400 : Forest ? 3160+SparkStep : Recording!=null ? 4800-4*OffsetTicks : Patch ? 4800 : 2400;

    // The legacy accelerated challenge also offers a permanently closed gate.
    internal float GameSeconds(int steps) => steps*Pace/40f;
    internal int OutletSteps(bool hold) => hold && Pace==1 ? 0 : (hold ? 72 : 12)*40/Pace;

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
        if (Has("weather-start"))
        {
            if (!NativeWind || !Mortality || Pace!=6 ||
                !int.TryParse(File.ReadAllText(Path.Combine(path,"weather-start")),out int start) ||
                start<0 || start>420 || start%30!=0)
                throw new InvalidDataException("Expected a living paced wind trial with a start from 0 to 420 in 30-second intervals");
            OffsetTicks=start/30*50;
        }
        if (Has("wind.csv"))
        {
            if (!Has("weather-start")) throw new InvalidDataException("Wind replay requires a weather window");
            Recording=Path.Combine(path,"wind.csv");
        }
        Sensor=Has("sensor-outlet");
        Forest=Has("forest");
        SaveIncident=Has("save-incident");
        if (SaveIncident && (Recording==null || OffsetTicks!=(Forest ? 400 : 500) || !ExportAftermath || !ExportScars))
            throw new InvalidDataException("Expected matching recorded wind with aftermath and scars");
        Trace=Has("trace-pines");
        if (Trace && (Recording==null || (SaveIncident && !Forest)))
            throw new InvalidDataException("Tree traces require a complete wind replay without incident saves");
        Ash=Has("ash-source");
        if (Ash)
        {
            if (!Trace || (ExportAftermath && !ExportScars))
                throw new InvalidDataException("Ash needs a complete tree trace and scars for aftermath export");
            TagSpark=File.ReadAllText(Path.Combine(path,"ash-source")).Trim() switch
            {
                "spark" => true,
                "soil" => false,
                _ => throw new InvalidDataException("Expected soil or spark as ash source")
            };
        }
        Traffic=Has("trace-traffic");
        if (Traffic && !Trace)
            throw new InvalidDataException("Worker positions require a matching tree trace");
        Fell=Has("fell-pines");
        if (Fell && (!Trace || !ExportAftermath || !ExportScars))
            throw new InvalidDataException("Felling needs a traced wind replay with full aftermath export");
        WaitForCooling=Has("cool-salvage");
        if (WaitForCooling && !Fell)
            throw new InvalidDataException("Delayed salvage requires fell-pines");
        if (Has("spark-tile"))
        {
            if (Recording==null || (SaveIncident && !Forest) ||
                !int.TryParse(File.ReadAllText(Path.Combine(path,"spark-tile")),out int tile) ||
                tile/16<1 || tile/16>6 || tile%16<1 || tile%16>14)
                throw new InvalidDataException("Expected an interior ignition in a recorded trial");
            Ignition=tile;
        }
        bool channel=Has("patch-channel");
        if (Sensor)
        {
            if (!Has("weather-start") || !Has("tank-reserve") || Spill || channel || Interactive ||
                !int.TryParse(File.ReadAllText(Path.Combine(path,"sensor-outlet")),out int seconds) ||
                (seconds!=12 && seconds!=72))
                throw new InvalidDataException("Expected a paid wind trial with a 12 or 72 second outlet");
            DrainDelay=OutletSteps(seconds==72);
        }
        if (Has("bucket-route"))
        {
            if ((!Sensor && !Interactive) || DrainDelay!=OutletSteps(true) || !Trace || OffsetTicks!=400 ||
                Ignition!=101 || !ExportAftermath || !ExportScars || Fell)
                throw new InvalidDataException("Bucket trial needs the traced 72-second tile 101 replay at offset 240");
            int height=1;
            if (Has("channel-height") && !int.TryParse(File.ReadAllText(Path.Combine(path,"channel-height")),out height))
                throw new InvalidDataException("Expected whole wall height");
            bool relay=File.ReadAllText(Path.Combine(path,"bucket-route")).Trim() switch
            {
                "runners" => false,
                "relay" => true,
                _ => throw new InvalidDataException("Expected runners or relay")
            };
            Buckets=new BucketPlan(relay,height);
            if (Buckets.PourSteps[Buckets.PourSteps.Length-1]>=DrainDelay)
                throw new InvalidDataException("Delivery would miss the outlet");
        }
        else if (Has("channel-height")) throw new InvalidDataException("Height needs a bucket route");
        if (Has("soil-pool"))
        {
            if (!Ash || TagSpark || Sensor || Interactive || Fell || OffsetTicks!=400 || Ignition!=101)
                throw new InvalidDataException("Test pool needs the dedicated soil replay");
            BadwaterPool=File.ReadAllText(Path.Combine(path,"soil-pool")).Trim() switch
            {
                "clean" => false,
                "badwater" => true,
                _ => throw new InvalidDataException("Expected clean or badwater")
            };
        }
        Relief=Has("terrain");
        RidgePines=Has("ridge-pines");
        if (RidgePines && !Relief)
            throw new InvalidDataException("Elevated pines require the terrain study");
        bool ridgeSpark=RidgePines && (Ignition==21 || Ignition==22);
        bool validWeather=Forest ? OffsetTicks<=400 : OffsetTicks==400;
        if (Relief && (!Ash || !TagSpark || Sensor || Interactive || Fell || !validWeather || (!ridgeSpark && Ignition!=101)))
            throw new InvalidDataException("Terrain requires the traced dry spark study");
        RidgeFilm=Has("ridge-film");
        if (RidgeFilm && !RidgePines) throw new InvalidDataException("Ridge film requires elevated pines");
        if (Has("bucket-film") && Buckets==null) throw new InvalidDataException("Expected a bucket route to film");
        Film=RidgeFilm || Has("bucket-film");
        PlanBreak=Has("plan-break");
        PlanIgnition=Has("plan-ignition");
        if (PlanIgnition && (!Forest || !PlanBreak || OffsetTicks!=350))
            throw new InvalidDataException("Choose ignition on the forest forecast beginning at 210 seconds");
        if (PlanBreak || Has("clearing"))
        {
            if (PlanBreak && Has("clearing")) throw new InvalidDataException("Choose a single cutting plan");
            if (!RidgePines || Ignition!=22 || Film || !Traffic || !ExportAftermath)
                throw new InvalidDataException("Clearing requires the lower pine, traffic and aftermath");
            if (!PlanBreak) ClearTiles=ParseClearing(File.ReadAllText(Path.Combine(path,"clearing")).Trim());
        }
        if (Forest)
        {
            if (!RidgePines || !ExportAftermath || !ExportScars || Film || (PlanBreak && Has("forest-film")))
                throw new InvalidDataException("Expected a traced ridge aftermath without conflicting cameras");
            Ignition=ForestIndex(Ignition);
            if (ClearTiles!=null) ClearTiles=Array.ConvertAll(ClearTiles,ForestIndex);
        }
        if (Has("preparation"))
        {
            if (!Forest || ClearTiles is not { Length: 1 } || ClearTiles[0]!=ForestIndex(23) ||
                !int.TryParse(File.ReadAllText(Path.Combine(path,"preparation")),out int seconds) ||
                seconds<0 || seconds>180 || seconds%3!=0)
                throw new InvalidDataException("Expected an eastern forest cut with 0 to 180 seconds in multiples of three");
            PreparationTicks=seconds/3*5;
        }
        ForestFilm=Has("forest-film");
        if (ForestFilm && !Forest) throw new InvalidDataException("Forest camera requires forest");
        Film|=ForestFilm;
        if (SaveIncident && Forest && (ClearTiles!=null || Film || PlanBreak || Traffic || Ignition!=ForestIndex(22)))
            throw new InvalidDataException("Forest incident requires the uncut lower spark without traffic or film");
        ProfileExchange=Has("profile-exchange");
        FollowBurn=Has("follow-burn");
        FollowCrew=Has("follow-crew");
        if (FollowCrew && (FollowBurn || OffsetTicks>400))
            throw new InvalidDataException("Expected only one dry pond continuation");
        RootWater=Has("root-water");
        TraceRoots=Has("trace-roots") || RootWater;
        if (RootWater && (PlanIgnition || PreparationTicks!=null))
            throw new InvalidDataException("Active root uptake requires the fixed ignition study");
        if (TraceRoots && (!Forest || SaveIncident || Continuing || !Trace))
            throw new InvalidDataException("Root observations need a fresh forest trace");
        if (Continuing && (!Forest || (FollowBurn && OffsetTicks!=350) || SaveIncident || Ignition!=ForestIndex(22) ||
            PlanBreak || ClearTiles!=null || Film || Traffic || ProfileExchange))
            throw new InvalidDataException("Expected a recorded forest continuation without new orders");
        if (ProfileExchange && (!Relief || Film || PlanBreak || ClearTiles!=null || SaveIncident))
            throw new InvalidDataException("Exchange timing requires an unfilmed, uncut terrain trace");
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
        Runner=Has("runner");
        Watch=Has("watch");
        WatchFilm=Has("watch-film");
        SaveBucket=Has("save-bucket");
        ResumeBucket=Has("resume-bucket");
        Backup=Has("backup");
        Shift=Has("shift");
        if (Shift && (!Backup || !Watch || SaveBucket==ResumeBucket))
            throw new InvalidDataException("A full shift needs a two-flag checkpoint or continuation");
        Interrupt=Has("interrupt") || Backup;
        Busy=Has("busy");
        if (Backup && (Has("interrupt") || Has("pair") || Busy))
            throw new InvalidDataException("Expected one backup trial");
        Pair=Has("pair") || Busy || Backup;
        Demolition=Has("demolition");
        OutageDelivery=Has("outage-delivery");
        var disruptions=new[] { Demolition, OutageDelivery, Has("outage") };
        Outage=disruptions.Any(x=>x);
        if (disruptions.Count(x=>x)>1) throw new InvalidDataException("Conflicting outage trials");
        if (Outage && (Has("recall") || Has("front") || Has("detour") || !Runner ||
            WatchFilm || SaveBucket || ResumeBucket || Pair || Interrupt))
            throw new InvalidDataException("Expected a separate storage outage trial");
        Recall=Has("recall");
        Detour=Has("detour");
        Front=Has("front") || Detour;
        Demand=Has("reserve");
        if (Demand && (!Runner || Outage || Recall || Front || WatchFilm || SaveBucket || ResumeBucket || Pair || Interrupt))
            throw new InvalidDataException("Expected a separate reserve drill");
        if (Interrupt && (!Runner || (Pair && !Backup) || Recall || Front || WatchFilm || (Watch && !Backup)))
            throw new InvalidDataException("Expected a separate interrupted trip");
        if (Pair && (WatchFilm || (Watch && !Busy && !Backup) || (Busy && Has("pair")) || !Runner || Recall || Front || (!Backup && (SaveBucket || ResumeBucket))))
            throw new InvalidDataException("Expected a fresh two-flag trial");
        if ((Detour && Has("front")) || (Recall && (Front || Watch)) || ((Recall || Front) && (!Runner || WatchFilm)))
            throw new InvalidDataException("Expected one runner challenge without recording");
        if ((SaveBucket || ResumeBucket) && (!Runner || (Watch && !ResumeBucket && !Backup) || WatchFilm || Recall || Front || SaveBucket==ResumeBucket))
            throw new InvalidDataException("Expected an isolated runner snapshot or continuation");
        if ((WatchFilm && !Watch) || (Watch && !Runner))
            throw new InvalidDataException("Watch needs a runner trial");
        if (Runner && (!Forest || !Traffic || !RootWater || OffsetTicks!=400 || Ignition!=110 ||
            SaveIncident || Continuing || ClearTiles!=null || ProfileExchange || Film || !HasOneDrillMode(path)))
            throw new InvalidDataException("Expected one fresh dry runner fixture");
        PlanPond=Has("plan-pond");
        Irrigation=Has("irrigation") || PlanPond;
#if STANDING_SALVAGE
        if (!Irrigation || Fell) throw new InvalidDataException("Standing salvage requires the uncut pond trial");
#endif
        PondFilm=Has("pond-film");
        if (Has("crew.csv"))
        {
            if (!PlanPond || PondFilm || Has("irrigation") || SaveIncident)
                throw new InvalidDataException("Crew replay needs a fresh pond plan");
            Routes=new PondRoutes(File.ReadAllLines(Path.Combine(path,"crew.csv")));
        }
        if (PondFilm && !PlanPond) throw new InvalidDataException("Pond film requires the water reserve planner");
        if (Irrigation && (!RootWater || !Has("tank-reserve") || (Routes==null ? OffsetTicks!=400 : OffsetTicks>400) ||
            Ignition!=ForestIndex(22) || PlanBreak || ClearTiles!=null || Film || ProfileExchange))
            throw new InvalidDataException("Expected an uncut forest with root uptake and a tank reserve");
        if (Has("tank-reserve"))
        {
            if ((!channel && !Interactive && !Sensor && !Irrigation) || !Mortality)
                throw new InvalidDataException("Expected a living flood trial with mortality");
            Reserve=Path.Combine(path,"tank-reserve");
        }
        if (Interactive && (!Mortality || Release!=0 || SaveIncident ||
            (Pace!=1 && (Recording==null || Reserve==null))))
            throw new InvalidDataException("Expected a living trial with mortality, either fast or a paid wind replay, without scripted releases or incident saves");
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
