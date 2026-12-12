using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.Buildings;
using Timberborn.CameraSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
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
    EntityRegistry entities, Ticker ticker, GameSaver saver, CameraService camera) : IUpdatableSingleton
{
    private int frames;
    private bool finished;
    private float start;
    private long revision;
    private WardenStation station;
    private WardenExecutor actor;
    private string last;
    private int held;
    private bool pause;

    public void UpdateSingleton()
    {
        if (finished || loader.LoadedSave?.SaveName != GroveDrill.Name) return;
        try
        {
            if (++frames < 60) { speed.ChangeSpeed(0); return; }
            if (frames == 60)
            {
                pause = File.ReadAllText(FileAt("warden")) == "pause";
                actor = entities.Entities.Select(e => e.GetComponent<WardenExecutor>())
                    .Single(a => a && a.Phase == WardenPhase.Applying && a.GetComponent<WardenEquipment>().Loaded);
                station = entities.Entities.Select(e => e.GetComponent<WardenStation>())
                    .Single(s => s && s.Workplace.AssignedWorkers.Any(w => w.GetComponent<WardenExecutor>() == actor));
                start = Time.realtimeSinceStartup;
                revision = field.Revision;
            }
            Observe();
            if (frames < 95) return;
            if (frames == 95)
            {
                if (pause) station.GetComponent<PausableBuilding>().Pause();
                speed.ChangeSpeed(1);
                return;
            }
            if (field.Revision - revision < 7 && Time.realtimeSinceStartup - start < 32) return;
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return;
            ticker.FinishFullTick();
            Observe();
            using var stream = new FileStream(FileAt("after.timber"), FileMode.CreateNew);
            saver.SaveWithoutFinishingTick(stream);
            Debug.Log("WARDEN finished");
        }
        catch (Exception e) { Debug.LogError("WARDEN failed " + e); }
        finished = true;
        Application.Quit();
    }

    private static string FileAt(string file) => Path.Combine(GroveDrill.Directory, file);

    private void Observe()
    {
        var model = actor.GetComponent<CharacterModel>().Model;
        var angle = frames < 72 ? 0 : frames < 84 ? -53 : frames < 95 ? 146 : 0;
        camera.RestoreState(new CameraState(model.position + Vector3.up * .36f, -6.8f, angle, 24));
        var state = $"phase={actor.Phase} loaded={actor.GetComponent<WardenEquipment>().Loaded} " +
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
            Debug.Log($"FIT {actor.Phase} parts={expected * 4}");
            ScreenCapture.CaptureScreenshot(FileAt($"gear-{frames:D4}-{actor.Phase}.png"));
        }
    }
}
