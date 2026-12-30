using System;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.InventorySystem;
using Timberborn.BlockingSystem;
using Timberborn.DeconstructionSystem;
using Timberborn.RecoveredGoodSystem;
using Timberborn.ConstructionSites;
using Timberborn.TemplateSystem;
using Timberborn.Cutting;
using Timberborn.CameraSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.SelectionSystem;
using Timberborn.Localization;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.ToolSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Research;

[Context("Game")]
public sealed class ObserveBellConfiguration : Configurator
{
    protected override void Configure() => Bind<BellObserver>().AsSingleton();
}

public sealed partial class BellObserver(GameLoader loader, SpeedManager speed, FireSafetyField field,
    EntityRegistry entities, EntityService service, Ticker ticker, GameSaver saver, FireBellMobilization response, ILoc loc,
    TimberbornFireRuntime runtime, ConstructionFactory construction, TemplateNameMapper templates, BlockValidator validator,
    ToolGroupService groups, CameraService camera, EntitySelectionService selection, BrigadeDutyFragment panel) : IUpdatableSingleton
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
    private bool gear;
    private AlarmReview tower;
    private BellPourReview pour;
    private bool salvage;
    private bool pauseLoaded;
    private bool savingReturn;
    private bool followReturn;
    private int duration = 25;
    private LivingNaturalResource pine;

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
                var mode = File.ReadAllText(FileAt("bell"));
                if (mode == "held")
                {
                    BeginHeldBucket(remove: false);
                    return;
                }
                bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b);
                ResponseIcon.Verify(bell, "FireBell");
                var returns = bell.Returns;
                if (!returns.Enabled || returns.PublicInput || !returns.PublicOutput ||
                    returns.Capacity != FireBellStation.BrigadeLimit ||
                    bell.GetComponent<IInventoryValidator>() is not { ValidInventory: true } ||
                    bell.GetComponent<BlockableObject>() is not { IsUnblocked: true })
                    throw new InvalidDataException("Missing or blocked bucket return store");
                donor = entities.Entities.Select(e => e.GetComponent<FireBrigadeWorkplace>()).Single(d => d && d.Volunteers);
                if (mode is "salvage" or "remove")
                {
                    var block = bell.GetComponent<BlockObject>();
                    if (block.Coordinates != new Vector3Int(16,18,4) || !block.Positioned || block.IsPreview ||
                        !bell.GetEnabledComponent<Deconstructible>() || returns.AmountInStock("Water") != (mode == "remove" ? 0 : 1) ||
                        RecoveredWater() != 0)
                        throw new InvalidDataException("Unexpected salvage fixture");
                    if (mode == "remove")
                    {
                        BeginHeldBucket(remove: true);
                        return;
                    }
                    salvage = true;
                    service.Delete(block);
                    speed.ChangeSpeed(1);
                    return;
                }
                pauseLoaded = mode == "pause";
                delivery = File.Exists(FileAt("delivery"));
                saveDelivery = delivery && mode == "observe";
                if (mode == "resume")
                    duration = int.Parse(File.ReadAllText(FileAt("remaining")));
                var restoredPhase = delivery ? BorrowedDutyPhase.ApproachingFire : BorrowedDutyPhase.Returning;
                actor = mode == "resume"
                    ? entities.Entities.Select(e => e.GetComponent<BorrowedDutyExecutor>())
                        .Single(a => a && a.Phase == restoredPhase && a.GetComponent<WardenEquipment>().Loaded)
                    : donor.Workplace.AssignedWorkers.Single().GetComponent<BorrowedDutyExecutor>();
                pine = entities.Entities.Select(e => e.GetComponent<LivingNaturalResource>())
                    .Single(t => t && t.GetComponent<BlockObject>().Coordinates == new Vector3Int(23,10,4));
                gear = File.Exists(FileAt("gear"));
                if (File.Exists(FileAt("tower")))
                {
                    selection.Unselect();
                    tower = new AlarmReview(bell, mode == "observe");
                }
                else if (gear)
                {
                    selection.Unselect();
                    pour = new BellPourReview(mode == "observe", File.Exists(FileAt("film")));
                }
                else if (mode == "resume")
                {
                    followReturn = !delivery;
                    selection.Select(actor.GetComponent<EntityComponent>());
                }
                else if (File.Exists(FileAt("workplace")))
                {
                    flagCheck = FlagCheck.Before;
                    selection.Select(donor.GetComponent<EntityComponent>());
                }
                else selection.Select(bell);
                camera.RestoreState(new CameraState(new Vector3(25,4,14), -.3f, 0, 52));
                start = Time.realtimeSinceStartup;
                revision = field.Revision;
                if (File.Exists(FileAt("fresh")))
                {
                    if (!field.Ready || field.IsBurning(21023)) throw new InvalidDataException("Expected a cold pine");
                    runtime.RegisterChange(new Wildfire.Core.FireSimChange(21023, Ignite: true));
                    Debug.Log("BELL fresh pine");
                }
                Observe();
                if (flagCheck == FlagCheck.Disabled) speed.ChangeSpeed(2);
                return;
            }
            if (reviewIncoming && InspectReceivingBell()) return;
            if (recovery != Recovery.None)
            {
                ObserveHeldBucket();
                return;
            }
            if (salvage)
            {
                if (frames > 600) throw new InvalidDataException("Missing recovered water");
                if (RecoveredWater() == 0) return;
                speed.ChangeSpeed(0);
                if (speed.CurrentSpeed != 0) return;
                ticker.FinishFullTick();
                if (RecoveredWater() != 1 || entities.Entities.Any(e => e.GetComponent<FireBellStation>()))
                    throw new InvalidDataException("Expected one recovered water and no bell");
                Export("after.timber");
                Debug.Log("BELL finished salvage=1");
                finished = true;
                Application.Quit();
                return;
            }
            Observe();
            InspectWorkplace();
            if (delivery && InspectDelivery()) return;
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
            if (flagCheck is not (FlagCheck.Disabled or FlagCheck.Done))
                throw new InvalidDataException($"Incomplete workplace review at {flagCheck}");
            if (followReturn && (!sawReturn || !sawDeposit))
                throw new InvalidDataException("Missing selected volunteer return or deposit");
            Export("after.timber");
            pour?.Finish(GroveDrill.Directory);
            tower?.Finish(GroveDrill.Directory);
            Debug.Log($"BELL finished dead={pine.IsDead} yieldRemoved={pine.GetComponent<Cuttable>().Yielder.IsYieldRemoved}");
        }
        catch (Exception e) { Debug.LogError("BELL failed " + e); }
        finished = true;
        Application.Quit();
    }

    private int RecoveredWater() => entities.Entities.Select(e => e.GetComponent<RecoveredGoodStack>())
        .Where(stack => stack && stack.Enabled).Sum(stack => stack.Inventory.AmountInStock("Water"));

    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);

    private void Export(string file)
    {
        using var stream = new FileStream(FileAt(file), FileMode.CreateNew);
        saver.SaveWithoutFinishingTick(stream);
    }

    private void Observe()
    {
        tower?.Inspect(field.Revision - revision, field.IsBurning(21023), camera, speed);
        if (gear)
        {
            var model = actor.GetComponent<CharacterModel>();
            pour.Inspect(actor, model.Model);
            if (!pour.Film(actor, model.Position, camera, speed))
                camera.RestoreState(new CameraState(model.Position + Vector3.up * .36f, -6.8f, 0, 26));
        }
        if (followReturn)
        {
            var model = actor.GetComponent<CharacterModel>();
            camera.RestoreState(new CameraState(model.Position + Vector3.up * .36f, -6.8f, 0, 26));
        }
        var state = $"ready={field.Ready} keeper={bell.HasKeeper} burning={field.IsBurning(21023)} " +
            $"phase={actor.Phase} owned={actor.NativeExecutionOwned} loaded={actor.GetComponent<WardenEquipment>().Loaded} " +
            $"assigned={donor.Workplace.AssignedWorkers.Any(w => w.GetComponent<BorrowedDutyExecutor>() == actor)} " +
            $"paused={donor.GetComponent<PausableBuilding>().Paused} status={response.Describe(bell, loc)}";
        if (last == state)
        {
            ++held;
            if (followReturn && held == 6) InspectResumedBucket();
            if (gear && held is 4 or 15 or 26 or 41) InspectGear();
            if (!followReturn && tower is null && pour?.Recording != true && (held == 6 || (gear && held is 16 or 28 or 42)))
                ScreenCapture.CaptureScreenshot(FileAt($"bell-{actor.Phase}-{field.Revision-revision}-{held}.png"));
            return;
        }
        held = 0;
        last = state;
        Debug.Log($"BELL change={field.Revision-revision} location={actor.Transform.position} {state}");
    }

    private void InspectGear()
    {
        var model = actor.GetComponent<CharacterModel>().Model;
        var renderers = model.GetComponentsInChildren<Renderer>(true);
        Renderer Find(string part) => renderers.SingleOrDefault(r =>
            r.transform.parent.name.StartsWith("wildfire/characters/attachments/brigade" + part + ".folktails",
                StringComparison.Ordinal));
        var bucket = Find("bucket");
        var water = Find("water");
        var active = actor.NativeExecutionOwned && actor.Phase != BorrowedDutyPhase.Idle;
        var loaded = actor.GetComponent<WardenEquipment>().Loaded;
        bool Visible(Renderer r) => r && r.enabled && r.gameObject.activeInHierarchy;
        if (Visible(bucket) != active || Visible(water) != (active && loaded))
            throw new InvalidDataException($"Bucket visibility disagrees with duty or inventory during {actor.Phase}");
        if (active)
        {
            // The bail changes the renderer bounds. Track the vessel and the
            // removable water surface in the pail's own coordinate system.
            var center = model.InverseTransformPoint(bucket.transform.TransformPoint(.5f, .164f, .5f));
            if (center.z < .14f || center.y < .12f || center.y > .43f || Mathf.Abs(center.x) > .11f)
                throw new InvalidDataException($"Pail outside its clearance bounds at {center}");
            if (loaded)
            {
                var level = bucket.transform.InverseTransformPoint(water.bounds.center);
                if (Vector3.Distance(level, new Vector3(.5f, .285f, .5f)) > .01f)
                    throw new InvalidDataException($"Water outside the pail at {level}");
            }
        }
        Debug.Log($"GEAR {actor.Phase} bucket={Visible(bucket)} water={Visible(water)}");
    }
}
