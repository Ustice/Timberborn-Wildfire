using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.Cutting;
using Timberborn.CameraSystem;
using Timberborn.SelectionSystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

[Context("Game")]
public sealed class ObserveBellConfiguration : Configurator
{
    protected override void Configure() => Bind<BellObserver>().AsSingleton();
}

public sealed class BellObserver(GameLoader loader, SpeedManager speed, FireSafetyField field,
    EntityRegistry entities, Ticker ticker, GameSaver saver, FireBellMobilization response, ILoc loc,
    CameraService camera, EntitySelectionService selection) : IUpdatableSingleton
{
    private int frames;
    private bool finished;
    private float start;
    private long revision;
    private FireBellStation bell;
    private FireBrigadeWorkplace donor;
    private BorrowedDutyExecutor actor;
    private string last;
    private int held;
    private bool pauseLoaded;
    private bool savingReturn;
    private int duration = 25;
    private LivingNaturalResource pine;

    public void UpdateSingleton()
    {
        if (finished || loader.LoadedSave?.SaveName != GroveDrill.Name) return;
        try
        {
            if (++frames < 60) { speed.ChangeSpeed(0); return; }
            if (frames == 60)
            {
                bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b);
                donor = entities.Entities.Select(e => e.GetComponent<FireBrigadeWorkplace>()).Single(d => d && d.Volunteers);
                var mode = File.ReadAllText(FileAt("bell"));
                pauseLoaded = mode == "pause";
                if (mode == "resume")
                    duration = int.Parse(File.ReadAllText(FileAt("remaining")));
                actor = mode == "resume"
                    ? entities.Entities.Select(e => e.GetComponent<BorrowedDutyExecutor>())
                        .Single(a => a && a.Phase == BorrowedDutyPhase.Returning && a.GetComponent<WardenEquipment>().Loaded)
                    : donor.Workplace.AssignedWorkers.Single().GetComponent<BorrowedDutyExecutor>();
                pine = entities.Entities.Select(e => e.GetComponent<LivingNaturalResource>())
                    .Single(t => t && t.GetComponent<BlockObject>().Coordinates == new Vector3Int(23,10,4));
                selection.Select(bell);
                camera.RestoreState(new CameraState(new Vector3(25,4,14), -.3f, 0, 52));
                start = Time.realtimeSinceStartup;
                revision = field.Revision;
                Observe();
                speed.ChangeSpeed(2);
                return;
            }
            Observe();
            if (pauseLoaded && actor.Phase == BorrowedDutyPhase.ApproachingFire && actor.GetComponent<WardenEquipment>().Loaded)
            {
                pauseLoaded = false;
                donor.GetComponent<PausableBuilding>().Pause();
                savingReturn = true;
                Debug.Log("BELL paused flag");
            }
            if (savingReturn && actor.Phase == BorrowedDutyPhase.Returning)
            {
                speed.ChangeSpeed(0);
                if (speed.CurrentSpeed != 0) return;
                ticker.FinishFullTick();
                if (actor.Phase != BorrowedDutyPhase.Returning || !actor.GetComponent<WardenEquipment>().Loaded ||
                    !actor.NativeExecutionOwned || !donor.GetComponent<PausableBuilding>().Paused)
                    throw new InvalidDataException("Expected a loaded return from a paused flag");
                Export("return.timber");
                Debug.Log($"BELL saved return at {field.Revision - revision}");
                savingReturn = false;
                speed.ChangeSpeed(2);
                return;
            }
            if (field.Revision - revision < duration && Time.realtimeSinceStartup - start < 40) return;
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return;
            ticker.FinishFullTick();
            Observe();
            Export("after.timber");
            Debug.Log($"BELL finished dead={pine.IsDead} yieldRemoved={pine.GetComponent<Cuttable>().Yielder.IsYieldRemoved}");
        }
        catch (Exception e) { Debug.LogError("BELL failed " + e); }
        finished = true;
        Application.Quit();
    }

    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);

    private void Export(string file)
    {
        using var stream = new FileStream(FileAt(file), FileMode.CreateNew);
        saver.SaveWithoutFinishingTick(stream);
    }

    private void Observe()
    {
        var state = $"ready={field.Ready} keeper={bell.HasKeeper} burning={field.IsBurning(21023)} " +
            $"phase={actor.Phase} owned={actor.NativeExecutionOwned} loaded={actor.GetComponent<WardenEquipment>().Loaded} " +
            $"assigned={donor.Workplace.AssignedWorkers.Any(w => w.GetComponent<BorrowedDutyExecutor>() == actor)} " +
            $"paused={donor.GetComponent<PausableBuilding>().Paused} status={response.Describe(bell, loc)}";
        if (last == state)
        {
            if (++held == 6)
                ScreenCapture.CaptureScreenshot(FileAt($"bell-{actor.Phase}-{field.Revision-revision}.png"));
            return;
        }
        held = 0;
        last = state;
        Debug.Log($"BELL change={field.Revision-revision} location={actor.Transform.position} {state}");
    }
}
