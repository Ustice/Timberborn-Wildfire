using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Wildfire.Timberborn.FireResponse;
using Timberborn.CameraSystem;
using Timberborn.CoreUI;
using Timberborn.EntitySystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TerrainSystem;
using Timberborn.TimeSystem;
using Timberborn.WaterSystem;
using Timberborn.ToolSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Tools;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Research;

[Context("Game")]
public sealed class ObserveBurnConfiguration : Configurator
{
    protected override void Configure()
    {
        Bind<GroveFloodgate>().AsSingleton();
        Bind<BurnObserver>().AsSingleton();
    }
}

public sealed class BurnObserver(GameLoader loader, SpeedManager speed, FireSafetyField field,
    EntityRegistry entities, Ticker ticker, GameSaver saver, TimberbornBurnSelectedEntityTool tool,
    ITerrainService terrain, IThreadSafeWaterMap water, IWaterService liquid, GroveFloodgate gate,
    EntityService service, NativeResourceCoordinator resources, PanelStack panels, CameraService camera, ToolGroupService groups) : IUpdatableSingleton
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private int frame;
    private bool settling;
    private BorrowedDutyExecutor[] volunteers;
    private bool done;
    private float start;
    private long initial, last = -1;
    private BlockObject pine;
    private FireBellStation bell;
    private int root;
    private CrewWatch crew;
    private readonly int elapsed = File.Exists(FileAt("crew-step")) ? int.Parse(File.ReadAllText(FileAt("crew-step"))) : 0;
    private DialogBox dialog;
    private readonly int release = File.Exists(FileAt("release")) ? int.Parse(File.ReadAllText(FileAt("release"))) : 0;
    private readonly string mode = File.ReadAllText(FileAt("burn"));

    public void UpdateSingleton()
    {
        if (done || loader.LoadedSave?.SaveName != GroveDrill.Name) return;
        try
        {
            if (settling)
            {
                if (field.Revision == initial && Time.realtimeSinceStartup - start < 15) return;
                speed.ChangeSpeed(0);
                if (speed.CurrentSpeed != 0) return;
                ticker.FinishFullTick();
                if (field.Revision - initial != 1) throw new InvalidDataException("Expected one preparation step");
                settling = false;
            }
            if (++frame <= 120)
            {
                speed.ChangeSpeed(0);
                Prepare();
                return;
            }
            long step = field.Revision - initial;
            crew?.Observe(step);
            if (last != step)
            {
                last = step;
                string trips = string.Join(",", volunteers.Where(v => v.Phase != BorrowedDutyPhase.Idle)
                    .Select(v => $"{v.Phase}/{v.GetComponent<WardenEquipment>().Loaded}"));
                Debug.Log($"BURN step={step} base={field.IsBurning(root)} middle={field.IsBurning(root+5000)} top={field.IsBurning(root+10000)} keeper={bell.HasKeeper} dead={pine.GetComponent<LivingNaturalResource>().IsDead} active={trips}");
                if (gate.Active)
                {
                    ticker.FinishFullTick();
                    gate.Observe(step);
                    if (gate.CaptureContinuation(step))
                    {
                        Export($"continued-{step}.timber");
                        ScreenCapture.CaptureScreenshot(FileAt($"continued-{step}.png"));
                    }
                    if (!gate.Continuing && (step is 4 or 7 or 10 or 15 || gate.HasSensor && step is 2 or 3 or 11 or 12 or 13 or 14 or 17))
                    {
                        Export($"gate-{step}.timber");
                        ScreenCapture.CaptureScreenshot(FileAt($"gate-{step}.png"));
                    }
                }
                if (crew != null && !gate.Active && step is >= 4 and <= 10 or 15)
                {
                    ticker.FinishFullTick();
                    Export($"crew-{step}.timber");
                    ScreenCapture.CaptureScreenshot(FileAt($"watch-{step}.png"));
                }
                if (release > 0) Flood(step);
                if (step is 1 or 6 or 12 or 25 or 45 or 51 or 52 or 53 or 58 or 65 or 80 or 110) ScreenCapture.CaptureScreenshot(FileAt($"burn-{step}.png"));
                if (step is 1 or 2 or 5 or 6 or 25 or 45 or 58 or 59 or 80 || (release == 30 && step == 120))
                {
                    speed.ChangeSpeed(0);
                    ticker.FinishFullTick();
                    Export(step == 1 ? "first.timber" : $"step-{step}.timber");
                    ReportWashout(step);
                    speed.ChangeSpeed((gate.HasSensor || gate.HasAir) && step == 1 ? 1 : 2);
                }
            }
            int duration = release is 30 or 160 ? 180 : gate.Duration;
            if (step + elapsed < duration && Time.realtimeSinceStartup - start < duration + 30) return;
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return;
            ticker.FinishFullTick();
            Export("after.timber");
            crew?.Finish();
            Debug.Log("BURN " + typeof(NativeResourceCoordinator).GetMethod("DescribeAshWashout", Private)
                .Invoke(resources, null));
            Debug.Log($"BURN finished step={field.Revision-initial}");
        }
        catch (Exception e) { Debug.LogError("BURN failed " + e); }
        done = true;
        Application.Quit();
    }

    private void Prepare()
    {
        if (frame == 20)
        {
            var at = new Vector3Int(23, mode == "stand" ? 3 : 10, 4);
            root = 20000 + at.y * 100 + at.x;
            pine = entities.Entities.Select(e => e.GetComponent<BlockObject>())
                .Single(b => b && b.Coordinates == at && b.GetComponent<LivingNaturalResource>());
            bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b);
            volunteers = entities.Entities.Select(e => e.GetComponent<BorrowedDutyExecutor>()).Where(v => v).ToArray();
            bool returning = elapsed > 0 && volunteers.Any(v => v.Phase == BorrowedDutyPhase.Returning);
            bool activePulse = elapsed > 0 ? !returning : gate.Continuing && (gate.HasSensor || gate.HasAir);
            if (!field.Ready || field.IsBurning(root) != activePulse)
                throw new InvalidDataException("Unexpected ignition state at the pine");
            if (File.Exists(FileAt("staffed")))
            {
                ticker.FinishFullTick();
                crew = new CrewWatch(entities);
                if (elapsed == 0) crew.Prepare(File.ReadAllText(FileAt("staffed")), terrain, water, liquid);
            }
            else if (mode != "resume" && File.Exists(FileAt("fixed"))) bell.GetComponent<PausableBuilding>().Pause();
            if (mode is "corner" or "clear")
            {
                var neighbours = entities.Entities.Select(e => e.GetComponent<BlockObject>())
                    .Where(b => b && b != pine && b.GetComponent<LivingNaturalResource>() &&
                        b.Coordinates.x is 22 or 23 && b.Coordinates.y is 10 or 11 && b.Coordinates.z == 4 &&
                        (mode == "clear" || b.Coordinates.x == 23 || b.Coordinates.y == 10)).ToArray();
                if (neighbours.Length != (mode == "corner" ? 2 : 3) || neighbours.Any(b => b.Name != pine.Name))
                    throw new InvalidDataException("Unexpected grove");
                foreach (var b in neighbours) service.Delete(b);
            }
            if (gate.Active)
            {
                ticker.FinishFullTick();
                gate.Prepare(mode == "resume");
                camera.RestoreState(gate.HasAir ? new CameraState(new Vector3(24f,4.4f,10f), -3.1f, 8, 40)
                    : new CameraState(new Vector3(24.5f,4,10.5f), -3.5f, 18, 48));
            }
            else camera.RestoreState(new CameraState(new Vector3(at.x + .5f,4,at.y + .5f), -4f, 0, 42));
            if (crew != null) camera.RestoreState(new CameraState(new Vector3(25.3f,4.25f,12.7f), -3.0f, 0, 54));
            groups.EnterToolGroup(groups.GetGroup("Demolishing"));
        }
        if (frame == 40) ScreenCapture.CaptureScreenshot(FileAt("tools.png"));
        if (frame == 50)
        {
            groups.ExitToolGroup();
            if (mode != "resume")
            {
                settling = true;
                initial = field.Revision;
                start = Time.realtimeSinceStartup;
                speed.ChangeSpeed(1);
            }
        }
        if (mode != "resume")
        {
            if (frame == 60 || frame == 95)
            {
                var at = pine.Coordinates;
                typeof(TimberbornBurnSelectedEntityTool).GetMethod("ActionCallback", Private)
                    .Invoke(tool, new object[] { new[] { pine }, at, at, false, false });
                var top = typeof(PanelStack).GetProperty("TopPanel", Private).GetValue(panels);
                dialog = (DialogBox)top.GetType().GetProperty("PanelController").GetValue(top);
                var message = string.Join(" ", dialog.GetPanel().Query<Label>().ToList().Select(l => l.text));
                Debug.Log("BURN review " + message.Replace("\n", " | "));
                var target = new Vector3(at.x + .5f, at.z, at.y + .5f);
                bool covered = bell.Operational && bell.Access.Accesses.Count > 0 &&
                    Vector3.Distance(target, bell.Access.Accesses[0]) <= FireBellStation.ResponseRange;
                if (!message.Contains("Ignition points: 1") ||
                    !message.Contains("Outside response range: " + (covered ? 0 : 1)))
                    throw new InvalidDataException("Review disagreed with the bell entrance");
            }
            if (frame == 75) ScreenCapture.CaptureScreenshot(FileAt("review.png"));
            if (frame == 80) dialog.OnUICancelled();
            if (frame == 90) { ticker.FinishFullTick(); Export("cancelled.timber"); }
            if (frame == 110) dialog.OnUIConfirmed();
        }
        if (frame == 120)
        {
            ticker.FinishFullTick();
            Export("queued.timber");
            if (elapsed > 0 && File.Exists(FileAt("recall"))) crew.Recall();
            initial = field.Revision;
            start = Time.realtimeSinceStartup;
            // Leave time for the early sensor saves and the first change of signal.
            speed.ChangeSpeed(gate.HasSensor || gate.HasAir ? 1 : 2);
        }
    }

    private void Flood(long step)
    {
        var tree = pine.Coordinates;
        var inlet = tree + Vector3Int.right;
        if (step == release)
        {
            ticker.FinishFullTick();
            if (!water.TryGetColumnFloor(inlet, out int floor) || floor != tree.z ||
                water.CellIsUnderwater(tree) || water.CellIsUnderwater(inlet))
                throw new InvalidDataException("Expected a dry inlet beside the tree.");
            float volume = File.Exists(FileAt("pulse")) ? .5f : 3f;
            if (release == 160)
            {
                Export("before-flow.timber");
                ReportWashout(step);
            }
            liquid.AddCleanWater(inlet, volume);
            Debug.Log(FormattableString.Invariant($"BURN release={step} volume={volume:R} dx=1"));
        }
        Debug.Log(FormattableString.Invariant($"BURN pool={step} inlet={water.WaterDepth(inlet):R} root={water.WaterDepth(tree):R} wet={water.CellIsUnderwater(tree)}"));
        if (step == release + 2 || step == release + 5 || step == release + 12)
        {
            speed.ChangeSpeed(0);
            ticker.FinishFullTick();
            Export($"pool-{step}.timber");
            ScreenCapture.CaptureScreenshot(FileAt($"pool-{step}.png"));
            speed.ChangeSpeed(2);
        }
    }

    private void ReportWashout(long step)
    {
        Debug.Log($"BURN water step={step} " + typeof(NativeResourceCoordinator).GetMethod("DescribeAshWashout", Private)
            .Invoke(resources, null));
    }

    private void Export(string file)
    {
        using var stream = new FileStream(FileAt(file), FileMode.CreateNew);
        saver.SaveWithoutFinishingTick(stream);
    }
}
