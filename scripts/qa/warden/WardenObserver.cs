using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.Buildings;
using Timberborn.BlockSystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Cutting;
using Timberborn.CameraSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.Timbermesh;
using Timberborn.TimeSystem;
using Timberborn.ToolSystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

[Context("Game")]
public sealed class ObserveWardenConfiguration : Configurator
{
    protected override void Configure() => Bind<WardenObserver>().AsSingleton();
}

public sealed class WardenObserver(GameLoader loader, SpeedManager speed, FireSafetyField field,
    EntityRegistry entities, Ticker ticker, GameSaver saver, ToolGroupService groups, CameraService camera,
    TimbermeshImporter importer) : IUpdatableSingleton
{
    private int frames;
    private bool finished;
    private float start;
    private long revision;
    private WardenStation station;
    private WardenExecutor actor;
    private string last;
    private int held;
    private string mode;
    private readonly SprayReview spray = new();
    private ResponseFilm film, crown;
    private bool filming, continued, photographed, aftermath, capturedSalvage;
    private LivingNaturalResource pine;
    private StationReview gauge;
    private SkirtFitting fitting;

    public void UpdateSingleton()
    {
        if (finished || loader.LoadedSave?.SaveName != GroveDrill.Name) return;
        try
        {
            if (++frames < 60)
            {
                speed.ChangeSpeed(0);
                ResponseIcon.Inspect(groups, frames);
                return;
            }
            if (frames == 60)
            {
                filming = File.Exists(FileAt("film"));
                mode = File.ReadAllText(FileAt("warden"));
                actor = entities.Entities.Select(e => e.GetComponent<WardenExecutor>())
                    .Single(a => a && a.Phase == WardenPhase.Applying && a.GetComponent<WardenEquipment>().Loaded);
                station = entities.Entities.Select(e => e.GetComponent<WardenStation>())
                    .Single(s => s && s.Workplace.AssignedWorkers.Any(w => w.GetComponent<WardenExecutor>() == actor));
                ResponseIcon.Verify(station, "WardenStation");
                gauge = new StationReview(station, File.Exists(FileAt("gauge")));
                pine = entities.Entities.Select(e => e.GetComponent<LivingNaturalResource>())
                    .Single(t => t && t.GetComponent<BlockObject>().Coordinates == new Vector3Int(27,10,4));
                string sample = FileAt("skirt.timbermesh");
                if (File.Exists(sample)) fitting = new SkirtFitting(importer, actor.GetComponent<CharacterModel>().Model, sample);
                start = Time.realtimeSinceStartup;
                revision = field.Revision;
            }
            fitting?.Advance(Time.unscaledDeltaTime * speed.CurrentSpeed);
            Observe();
            if (frames < 95) return;
            if (frames == 95)
            {
                if (mode == "pause") station.GetComponent<PausableBuilding>().Pause();
                speed.ChangeSpeed(1);
                return;
            }
            if (Time.realtimeSinceStartup - start >= 110) throw new TimeoutException("Warden trial stalled");
            int checkpoint = aftermath ? 102 : continued ? 42 : 7;
            if (field.Revision - revision < checkpoint) return;
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return;
            ticker.FinishFullTick();
            Observe();
            string save = aftermath ? "salvage.timber" : continued ? "outcome.timber" : "after.timber";
            using var stream = new FileStream(FileAt(save), FileMode.CreateNew);
            saver.SaveWithoutFinishingTick(stream);
            if (!continued)
            {
                continued = true;
                if (mode == "recall") station.GetComponent<PausableBuilding>().Pause();
                if (film) film.Save(GroveDrill.Directory);
                speed.ChangeSpeed(1);
                return;
            }
            var yield = pine.GetComponent<Cuttable>().Yielder;
            Debug.Log($"PINE step={field.Revision - revision} dead={pine.IsDead} removed={yield.IsYieldRemoved} logs={yield.Yield.Amount}");
            if (mode == "recall" && !aftermath)
            {
                aftermath = true;
                speed.ChangeSpeed(3);
                return;
            }
            gauge.Finish(mode);
            spray.Finish(mode switch { "pause" => 0, "recall" => 1, _ => 2 });
            if (crown) crown.Save(Directory.CreateDirectory(FileAt("crown")).FullName);
            Debug.Log($"WARDEN finished dead={pine.IsDead} yieldRemoved={pine.GetComponent<Cuttable>().Yielder.IsYieldRemoved}");
        }
        catch (Exception e) { Debug.LogError("WARDEN failed " + e); }
        finished = true;
        try { fitting?.Dispose(); }
        finally { Application.Quit(); }
    }

    private static string FileAt(string file) => Path.Combine(GroveDrill.Directory, file);

    private void Observe()
    {
        var model = actor.GetComponent<CharacterModel>().Model;
        var angle = frames < 72 ? 0 : frames < 84 ? -53 : frames < 95 ? 146 : 0;
        if (field.Revision - revision >= 39)
        {
            camera.RestoreState(new CameraState(new Vector3(27.5f, 5.1f, 10.5f), -6.2f, 182, 22));
            if (aftermath && !capturedSalvage && field.Revision - revision >= 98)
            {
                capturedSalvage = true;
                ScreenCapture.CaptureScreenshot(FileAt("salvage.png"));
            }
            if (!photographed && field.Revision - revision >= 41)
            {
                photographed = true;
                ScreenCapture.CaptureScreenshot(FileAt("pine.png"));
            }
        }
        else if (filming && frames >= 91)
        {
            float height = continued ? 5 : 4.5f;
            camera.RestoreState(new CameraState(new Vector3(26.5f, height, 10.5f), -6.94f, 182, 22));
            if (!film) film = new GameObject("Warden camera").AddComponent<ResponseFilm>();
            if (continued && !crown && actor.Phase == WardenPhase.Applying)
            {
                crown = new GameObject("Crown camera").AddComponent<ResponseFilm>();
                crown.Segment = "CROWN";
            }
        }
        else camera.RestoreState(new CameraState(model.position + Vector3.up * .36f, -6.8f, angle, 24));
        gauge.Inspect(camera, frames);
        spray.Inspect(actor, model);
        var state = $"upper={field.IsBurning(26027)} dead={pine.IsDead} phase={actor.Phase} loaded={actor.GetComponent<WardenEquipment>().Loaded} " +
            $"paused={station.GetComponent<PausableBuilding>().Paused} burning={field.IsBurning(21027)}";
        if (state != last)
        {
            last = state;
            held = 0;
            Debug.Log($"WARDEN step={field.Revision - revision} {state} position={model.position} {actor.Status}");
        }
        if (++held is 6 or 18 or 30 or 46 or 72)
        {
            var visible = model.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            int expected = actor.Phase == WardenPhase.Idle ? 0 : 1;
            foreach (var name in new[] { "helmet", "tank", "hose", "wand" })
            {
                var prefix = $"wildfire/characters/attachments/warden{name}.ironteeth";
                var parts = visible.Where(r => r.transform.parent.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
                if (parts.Length != expected)
                    throw new InvalidDataException($"Unexpected {name} count {parts.Length} for {actor.Phase}");
                if (name == "tank" && actor.Phase == WardenPhase.Applying)
                {
                    var tank = parts.Single();
                    var center = model.InverseTransformPoint(tank.bounds.center);
                    if (Mathf.Abs(center.x) > .1f || center.y < .24f || center.y > .48f || center.z > -.1f ||
                        center.z < -.34f || Vector3.Dot(model.up, tank.transform.parent.up) < .9f)
                        throw new InvalidDataException($"Tank outside fit bounds at {center}");
                }
            }
            fitting?.Inspect(actor.Phase.ToString(), expected == 1);
            Debug.Log($"FIT {actor.Phase} parts={expected * 4}");
            if (!filming) ScreenCapture.CaptureScreenshot(FileAt($"gear-{frames:D4}-{actor.Phase}.png"));
        }
    }
}
