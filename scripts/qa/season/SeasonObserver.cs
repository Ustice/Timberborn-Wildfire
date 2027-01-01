using System;
using System.IO;
using Bindito.Core;
using Timberborn.CameraSystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.EntitySystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.WeatherSystem;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Research;

[Context("Game")]
public sealed class SeasonConfiguration : Configurator
{
    protected override void Configure()
    {
        Bind<ThornRemovalWatch>().AsSingleton();
        Bind<DemolitionWatch>().AsSingleton();
        Bind<BadtideSoap>().AsSingleton();
        Bind<IdleFireWatch>().AsSingleton();
        Bind<GroveBurn>().AsSingleton();
        Bind<OrchardWatch>().AsSingleton();
        Bind<DistrictWatch>().AsSingleton();
        Bind<HarvestCollision>().AsSingleton();
        Bind<WarehouseGate>().AsSingleton();
        Bind<PlantSurfaceWatch>().AsSingleton();
        Bind<BellReviewWatch>().AsSingleton();
        Bind<BrigadePanelWatch>().AsSingleton();
        Bind<FireFocusWatch>().AsSingleton();
        Bind<WardenShiftWatch>().AsSingleton();
        Bind<WardenRouteWatch>().AsSingleton();
        Bind<SmokeSpeedWatch>().AsSingleton();
        Bind<HeatSensorWatch>().AsSingleton();
        Bind<SparkFinderWatch>().AsSingleton();
        Bind<HeatViewWatch>().AsSingleton();
        Bind<ShowerTrial>().AsSingleton();
#if MIST_TRIAL
        Bind<MistWatch>().AsSingleton();
#endif
#if FAN_TRIAL
        Bind<FanWatch>().AsSingleton();
#endif
        Bind<SoapWatch>().AsSingleton();
        Bind<CropWatch>().AsSingleton();
        Bind<AshWarehouseSmoke>().AsSingleton();
        Bind<AshWatch>().AsSingleton();
        Bind<AshDawnWatch>().AsSingleton();
        Bind<RunoffWatch>().AsSingleton();
        Bind<ShaftWatch>().AsSingleton();
        Bind<WarehouseFarm>().AsSingleton();
        Bind<MillWatch>().AsSingleton();
        Bind<PlatformWatch>().AsSingleton();
        Bind<SparkWatch>().AsSingleton();
        Bind<PlayerClock>().AsSingleton();
        Bind<SeasonObserver>().AsSingleton();
    }
}

// The optional planned burn is confined to explicitly marked private copies.
public sealed class SeasonObserver(Wildfire.Timberborn.FireBell.FireBellPreparationFragment bellPanel, GameLoader loader, SpeedManager speed, FireSafetyField field,
    Ticker ticker, GameSaver saver, IDayNightCycle clock, WeatherService weather, CameraService camera, DistrictWatch district, WarehouseGate gate, OrchardWatch orchard, GroveBurn burn,
    IdleFireWatch idle, BadtideSoap soapTrial, BrigadePanelWatch brigade, SparkWatch sparks, PlatformWatch platform, ShaftWatch shaft, MillWatch mill,
    AshWatch ash, AshDawnWatch ashDawn, RunoffWatch runoff, CropWatch crop, SoapWatch soap, ShowerTrial shower, HeatViewWatch heat, HeatSensorWatch hillside,
    ITimberbornWindProvider wind, DemolitionWatch demolition, ThornRemovalWatch thorns,
    TimberbornFireRuntime runtime, EntityRegistry entities, PlayerClock playerClock, PlantSurfaceWatch surfaces, BellReviewWatch consent, WardenShiftWatch shift, HarvestCollision harvest
#if MIST_TRIAL
    , MistWatch mist
#endif
#if FAN_TRIAL
    , FanWatch fan
#endif
    ) : IUpdatableSingleton
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private IncidentWatch incident;
    private readonly bool herbalist = File.Exists(FileAt("soap")) && File.ReadAllText(FileAt("soap")) == "herbalist";
    private readonly bool tank = File.Exists(FileAt("tank"));
    private readonly bool factory = File.Exists(FileAt("factory"));
    private readonly bool continuous = File.Exists(FileAt("factory")) && File.ReadAllText(FileAt("factory")) == "hold-live";
    private readonly bool factoryDay = File.Exists(FileAt("factory-day"));
    private readonly bool warehouse = File.Exists(FileAt("warehouse"));
    private bool watchWarehousePanel;
    private bool awaitingPostField;
    private bool awaitingWatchAlarm;
    private int factoryOffset;
#if WILDFIRE_INCIDENT_FILM
    private float nextFactoryFrame;
    private int factoryFrame;
#endif
    private readonly bool timber = File.Exists(FileAt("timber"));
    private int timberSample;
    private readonly bool recoveryDay = File.Exists(FileAt("follow-warden"));
    private readonly bool orchardTrial = File.Exists(FileAt("season-clock")) ||
        (File.Exists(FileAt("district")) && File.ReadAllText(FileAt("district")) == "station");
    private int start;
    private int frame, day, lastQuarter = -1;
    private long lastRevision;
    private bool done, approachingDawn;
    private float deadline;
    private readonly int finishDay = int.Parse(File.ReadAllText(FileAt("season")));
#if WILDFIRE_QUIET_TRACE
    private readonly QuietDispatchTrace dispatch = QuietDispatchTrace.Start();
#endif

    public void UpdateSingleton()
    {
        if (done || loader.LoadedSave?.SaveName != GroveDrill.Name) return;
        try
        {
            if (++frame < 60) { speed.ChangeSpeed(0); return; }
            if (!field.Ready)
            {
                if (frame < 600 && day == 0) return;
                throw new InvalidDataException("Fire field unavailable");
            }
            if (thorns.Active) { thorns.Observe(Checkpoint, Quit); return; }
#if MIST_TRIAL
            if (mist.Active) { mist.Observe(Checkpoint, Quit); return; }
#endif
#if FAN_TRIAL
            if (fan.Active) { fan.Observe(Checkpoint, Quit); return; }
#endif
            if (brigade.Active) { brigade.Observe(Checkpoint, speed, Quit, field.Revision, bellPanel); return; }
            if (sparks.BakeryTrial) { sparks.ObserveBakery(Checkpoint, speed, Quit, field.Revision); return; }
            if (runoff.Active) { runoff.Observe(Checkpoint, Quit); return; }
            if (ashDawn.Active) { ashDawn.Observe(Checkpoint, Quit); return; }
            if (ash.DestinationTest) { ash.ObserveDestination(Checkpoint, speed, Quit, field.Revision); return; }
            if (harvest.Active) { harvest.Observe(Checkpoint, Quit); return; }
            if (surfaces.Active) { surfaces.Observe(Checkpoint, Quit); return; }
            if (consent.Active) { consent.Observe(Checkpoint, Quit); return; }
            if (shift.Active) { shift.Observe(Checkpoint, Quit); return; }
            if (tank)
            {
                sparks.ObserveTank(speed, burn, field.Revision, Checkpoint, Quit);
                return;
            }
            if (idle.Active) { idle.Observe(Checkpoint, Quit); return; }
            if (soapTrial.Active)
            {
                soapTrial.Observe(field.Revision, Checkpoint, Quit);
                return;
            }
            if (burn.BadtideTrial)
            {
                burn.ObserveBadtide(camera, field, Checkpoint, Quit);
                return;
            }
            if (herbalist) { sparks.InspectHerbalist(district, Quit); return; }
            if (day == 0 && sparks.InspectStock(burn)) return;
            FrameWatch.Observe(field.Revision);
            if (day == 0)
            {
                if (clock.DayNumber >= finishDay || finishDay - clock.DayNumber > 30)
                    throw new InvalidDataException("Unexpected calendar");
                deadline = Time.realtimeSinceStartup + (factory ? 120 : 1200);
                lastRevision = field.Revision;
                if (File.Exists(FileAt("bucket-plan")))
                {
                    speed.ChangeSpeed(0);
                    ticker.FinishFullTick();
                    BucketReplay.Run(wind);
                    Quit();
                    return;
                }
                if (continuous) day = clock.DayNumber;
                else Checkpoint("opening");
                if (File.Exists(FileAt("waterfalls-post"))) PrepareWaterfalls();
                if (factory)
                {
                    factoryOffset = File.ReadAllText(FileAt("factory")) switch
                    {
                        "resume" or "hold-resume" => 3,
                        "follow" => 48,
                        _ => 0
                    };
#if WILDFIRE_INCIDENT_FILM
                    if (factoryOffset == 48)
                        camera.RestoreState(new CameraState(new Vector3(32f, 9f, 28.5f), -2.8f, 8, 52));
                    else if (factoryOffset == 0)
                        camera.RestoreState(new CameraState(new Vector3(34f, 9f, 24f), -2.8f, 10, 52));
#endif
                    if (File.Exists(FileAt("contacts"))) ContactWatch.Install(runtime, entities, FileAt("contacts"));
                    if (factoryOffset == 0) IgniteAt(34, 24, 9);
                    speed.ChangeSpeed(1);
                    return;
                }
                if (factoryDay)
                {
                    var mode = File.ReadAllText(FileAt("factory-day"));
                    watchWarehousePanel = WarehouseBell.WatchPanel(mode);
                    bool withGate = WarehouseGate.Enabled(mode);
                    if (WarehouseBell.Enabled(mode) || withGate)
                    {
                        if (withGate) gate.Prepare(mode, SaveAndResume);
                        else district.Prepare(mode);
                        Checkpoint("equipped");
                    }
                    bool paper = mode.StartsWith("paper", StringComparison.Ordinal);
                    var center = paper ? new Vector3(92f, 5f, 73f) : new Vector3(34f, 9f, 24f);
                    camera.RestoreState(withGate ? GateView() : new CameraState(center, -2.8f, 10, 52));
                    if (paper) IgniteAt(92, 73, 5);
                    else IgniteAt(34, 24, 9);
                }
                if (warehouse)
                {
                    // Reopen the settlement with its existing field, jobs and water.
                    bool flowing = File.ReadAllText(FileAt("warehouse")) == "flow";
                    camera.RestoreState(flowing ? GateView() : new CameraState(new Vector3(92f, 5f, 73f), -2.8f, 10, 52));
                    if (flowing) gate.Reopen();
                    district.CheckMarkers(0);
                }
                if (heat.Active || hillside.Active || demolition.Active) return;
                if (File.Exists(FileAt("soap")))
                {
                    if (File.ReadAllText(FileAt("soap")) == "check") { soap.Run(Checkpoint); Quit(); }
                    else shower.Start(district, Checkpoint, speed);
                    return;
                }
                if (crop.Active) { crop.Prepare(); return; }
                if (platform.Active || shaft.Active || mill.Active) return;
                if (ash.Active) { ash.Prepare(); if (ash.HoldAtOpening) return; }
                if (File.Exists(FileAt("incident")))
                {
                    start = int.Parse(File.ReadAllText(FileAt("incident")));
                    incident = new IncidentWatch(field, camera, start);
                    if (File.Exists(FileAt("district")))
                    {
                        var choice = File.ReadAllText(FileAt("district"));
                        district.Prepare(choice);
                        // Separate construction from harvests and new plantings before ignition.
                        if (choice == "prepared" && File.Exists(FileAt("hill-bridge"))) Checkpoint("built");
                    }
                }
                // Run the orchard lead-in
                // at 3× until IncidentWatch slows down for the ignition window.
                speed.ChangeSpeed(incident == null || orchardTrial ? 3 : 1);
            }
            else if (clock.DayNumber != day)
            {
                bool finish = clock.DayNumber >= finishDay || mill.Finished;
                Checkpoint(finish ? "end" : $"day-{clock.DayNumber}");
                if (finish)
                {
                    incident?.FinishTrace();
                    surfaces.AtDawn();
                    crop.Finish();
                    Debug.Log($"SEASON finished day={clock.DayNumber}");
                    Quit();
                    return;
                }
                speed.ChangeSpeed(3);
            }
            if (factory)
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Factory watch stalled");
                if (field.Revision >= 3 && sparks.Observe(speed)) return;
#if WILDFIRE_INCIDENT_FILM
                if (factoryOffset == 48 && Time.realtimeSinceStartup >= nextFactoryFrame)
                {
                    FrameWatch.Screenshot(FileAt($"follow-{++factoryFrame:D4}.png"));
                    nextFactoryFrame = Time.realtimeSinceStartup + .42f;
                }
#endif
                if (field.Revision == lastRevision) return;
                lastRevision = field.Revision;
                var tick = lastRevision + factoryOffset;
                if (continuous && tick < 48)
                {
                    if (tick is 6 or 12) ObserveFactory(tick);
                    return;
                }
                if (tick is 1 or 3 or 6 or 12 or 24 or 48 or 54 or 60 or 72 or 96)
                {
#if WILDFIRE_INCIDENT_FILM
                    if (factoryOffset == 0 && tick is 3 or 6 or 12 or 24)
                        FrameWatch.Screenshot(FileAt($"factory-view-{tick}.png"));
#endif
                    Checkpoint($"factory-{tick}");
                    if (tick == (factoryOffset == 48 ? 96 : 48)) { Debug.Log("FACTORY complete"); Quit(); return; }
                    speed.ChangeSpeed(1);
                }
                return;
            }
            if ((factoryDay || warehouse) && field.Revision > lastFactoryPhoto)
            {
                lastFactoryPhoto = field.Revision;
                if (lastFactoryPhoto is 3 or 6 or 12 or 18 or 24 or 36 or 48 or 72 or 96 or 144 or 192 or 240 or 360 or 450)
                {
                    district.CheckMarkers(lastFactoryPhoto);
                    // Step six is the bank access comparison used by the warehouse trial.
                    if (lastFactoryPhoto == 6 || FrameWatch.SeasonViews)
                        FrameWatch.Screenshot(FileAt($"district-{lastFactoryPhoto:D3}.png"));
                }
            }
            if (timber && timberSample < 4 && field.Revision >= 70 + timberSample * 40)
            {
                Checkpoint($"wood-{++timberSample}");
                speed.ChangeSpeed(3);
                return;
            }
            if (demolition.Active) { demolition.Observe(Checkpoint, Quit); return; }
            if (hillside.Active) { hillside.Observe(Checkpoint, Quit); return; }
            if (heat.Active) { heat.Observe(Checkpoint, Quit); return; }
            if (shower.Observe(Checkpoint, speed, Quit)) return;
            if (crop.Active && crop.Sample(Checkpoint, speed, Quit, field.Revision)) return;
            if (ash.Active) ash.Sample(Checkpoint, speed, Quit, field.Revision);
            if (shaft.Active) shaft.Sample(Checkpoint, speed, Quit, field.Revision);
            if (mill.Active) mill.Sample(Checkpoint, speed);
            if (mill.WireDone) { Quit(); return; }
            if (platform.Active && platform.Sample(Checkpoint, speed, Quit)) return;
            if (incident != null && orchardTrial) orchard.Observe(start + field.Revision);
            if (recoveryDay && lastRevision < 22 && field.Revision >= 22) speed.ChangeSpeed(3);
            incident?.Sample(Checkpoint, speed);
            if (incident != null) burn.Observe(start + field.Revision, incident.NextPine);
            gate.AfterDispatch();
            district.Observe(start + field.Revision);
            if (awaitingPostField || awaitingWatchAlarm) ObserveWaterfalls();
            if (watchWarehousePanel) WarehouseBell.ObservePanel(bellPanel, field.Revision, camera);
            if (brigade.WatchDelivery) brigade.FollowDelivery(bellPanel, speed, field.Revision);
            if (watchFoam) district.ObserveFoam(SaveAndResume);
            bellWatch?.Observe(bellPanel, start + field.Revision - 16320, clock.DayProgress, speed.CurrentSpeed);
            // A single frame at 3× can cross midnight and finish an extra game tick.
            // Return to ordinary speed for the final few ticks, keeping the exact audit.
            if (!approachingDawn && clock.DayProgress >= .99f)
            {
                approachingDawn = true;
                speed.ChangeSpeed(1);
            }
            if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Incomplete settlement watch");
            if (field.Revision - lastRevision >= 120)
            {
                Report("progress");
                lastRevision = field.Revision;
            }
            if (!FrameWatch.SeasonViews) return;
            int quarter = day * 4 + (int)(clock.DayProgress * 4);
            if (quarter == lastQuarter) return;
            lastQuarter = quarter;
            FrameWatch.Screenshot(FileAt($"view-{quarter}.png"));
        }
        catch (Exception e) { Debug.LogError("SEASON failed " + e); Quit(); }
    }

    private readonly BellWatch bellWatch = File.Exists(Path.Combine(GroveDrill.Directory, "bell-watch")) ? new() : null;

    // The matched pair still supplies one cartridge in the primed arm.
    // Skip the foam-only saves, tick flushes and screenshot on that trip.
    private readonly bool watchFoam = File.Exists(FileAt("warden-foam")) && !File.Exists(FileAt("warden-pair"));

    private static readonly int WaterfallsPine = new Wildfire.Core.FireGrid(128, 128, 33).ToIndex(70, 80, 5);

    private void PrepareWaterfalls()
    {
        start = 10;
        var mode = File.ReadAllText(FileAt("waterfalls-post"));
        awaitingWatchAlarm = mode is "active-watch" or "paused-watch";
        district.PrepareWaterfalls(awaitingWatchAlarm ? mode.Split('-')[0] : mode);
        Checkpoint("equipped");
        awaitingPostField = true;

        // Both watches begin in the same mid-fire save. Leave the partly
        // consumed pine in place while the native scheduler staffs the post.
        if (awaitingWatchAlarm)
            runtime.RegisterChange(new Wildfire.Core.FireSimChange(WaterfallsPine, SetHeat: 0, SetBurningLevel: 0));
    }

    private void ObserveWaterfalls()
    {
        if (playerClock.CompletedSteps == 0) return;
        if (awaitingPostField)
        {
            // Only the first dispatch imports the new buildings into the field.
            SaveAndResume("post-field");
            awaitingPostField = false;
        }
        if (!awaitingWatchAlarm || playerClock.LastTick < 34) return;
        if (playerClock.LastTick < 40)
        {
            // Slow down near the checkpoint so one frame cannot skip the alarm.
            if (speed.CurrentSpeed != 1) speed.ChangeSpeed(1);
            return;
        }
        Checkpoint("before-alarm");
        if (playerClock.LastTick != 40) throw new InvalidDataException("Missed Waterfalls alarm");
        awaitingWatchAlarm = false;
        runtime.RegisterChange(new Wildfire.Core.FireSimChange(WaterfallsPine, Ignite: true));
        speed.ChangeSpeed(3);
    }

    private void SaveAndResume(string file)
    {
        int prior = checked((int)speed.CurrentSpeed);
        Checkpoint(file);
        speed.ChangeSpeed(prior);
    }

    private static CameraState GateView() => new(new Vector3(92f, 5f, 75f), -2.8f, 15, 58);

    private long lastFactoryPhoto;

    private void IgniteAt(int x, int y, int z) => runtime.RegisterChange(new Wildfire.Core.FireSimChange(
        new Wildfire.Core.FireGrid(128, 128, 33).ToIndex(x, y, z), Ignite: true));

    // No pause, tick flush, save or read of the GPU buffers.
    private void ObserveFactory(long tick)
    {
        var observed = IncidentWatch.ReadField(field);
        int peak = 0, flames = 0;
        for (int z = 7; z <= 14; z++)
        for (int y = 18; y <= 30; y++)
        for (int x = 28; x <= 40; x++)
        {
            int index = x + observed.Width * (y + observed.Height * z);
            if ((observed.Cells[index] >> 13) != 0) flames++;
            peak = Math.Max(peak, (int)(observed.TransportFields[index] >> 3 & 7));
        }
        Debug.Log($"FACTORY district tick={tick} flames={flames} peak={peak}");
    }

    private void Checkpoint(string file)
    {
        FrameWatch.Saving();
        speed.ChangeSpeed(0);
        ticker.FinishFullTick();
        day = clock.DayNumber;
        approachingDawn = false;
        using var stream = new FileStream(FileAt(file + ".timber"), FileMode.CreateNew);
        saver.SaveWithoutFinishingTick(stream);
        // A rendered duty sample can land on either side of the save at the same fire tick.
        if (file.StartsWith("fire-", StringComparison.Ordinal)) district.RecordWaterCheckpoint(file + ".timber");
        if (file == "end") district.SaveWaterLedger(FileAt("bell-water.txt"));
        if (timber || file is "opening" or "end" && (File.Exists(FileAt("district")) || File.Exists(FileAt("aftermath"))))
            district.ObserveTimber(FileAt($"timber-{file}.csv"));
        Report(file);
    }

    private void Report(string tag) => Debug.Log(FormattableString.Invariant(
        $"SEASON {tag} day={clock.DayNumber} fraction={clock.DayProgress:R} hazard={weather.IsHazardousWeather} revision={field.Revision} elapsed={Time.realtimeSinceStartup:R} speed={speed.CurrentSpeed:R}"));

    private void Quit()
    {
        if (done) return;
        done = true;
        // Early checkpoints (including ash deliveries) also own a player
        // trace. Flush it once, even when a trial finishes before dawn.
        try { playerClock.Finish(); }
        catch (Exception e) { Debug.LogError("SEASON failed writing player trace " + e); }
        try
        {
#if WILDFIRE_QUIET_TRACE
            dispatch.Finish(FileAt("dispatch.tsv"));
#endif
            FrameWatch.Finish();
        }
        catch (IOException e) { Debug.LogError("SEASON failed writing frame trace " + e); }
        finally { Application.Quit(); }
    }
}
