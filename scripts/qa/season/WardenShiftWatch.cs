using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.BlockingSystem;
using Timberborn.Buildings;
using Timberborn.CameraSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.CoreUI;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Use the district clock and normal assignments. The shortage trial removes water. The closure trial adds heat.
public sealed class WardenShiftWatch(EntityRegistry entities, EntitySelectionService selection, CameraService camera,
    SpeedManager speed, WorkingHoursManager hours, IDayNightCycle clock, GroveBurn burn, WardenStationFragment panel, ILoc loc, FireSafetyField field, PlayerClock dispatches, TimberbornFireRuntime runtime, HeatView heat, FireFocusWatch focus)
{
    private static readonly string Marker = Path.Combine(GroveDrill.Directory, "warden-shift");
    private readonly string trial = File.Exists(Marker) ? File.ReadAllText(Marker) : null;
    private readonly PostNavigation posts = File.Exists(Path.Combine(GroveDrill.Directory, "warden-posts"))
        ? new(heat, selection) : null;
    private bool extended;
    private int? ExtensionAge => trial switch { "late-extra" => 3, "late-reopen" => 12, _ => null };
    private bool late => trial is "late" or "late-empty" || ExtensionAge.HasValue;
    private string mode => trial == "idle" || late ? "standby" : trial;
    private bool sawFlames;
    private readonly bool followTank = File.Exists(Path.Combine(GroveDrill.Directory, "warden-tank"));
    private VisualElement tankPanel;
    private int tankStage;
    private int settled;

    private static T Member<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);

    private object Renderer => Member<object>(runtime, "_gpuIndirectRenderer");
    public bool Active => mode != null;
    private long? ignition;
    private long opening;
    private string prior;
    private (int Stock, bool Loaded)? water;
    private WardenStation station;
    private Worker worker;
    private BlockObject tree;
    private DialogBox dialog;
    private int frame;
    private float deadline;
    private bool focused;
    private bool CheckCutaway => trial is "day" or "night";
    private Button showFire;
    private bool Working => worker.GetComponent<WorkerWorkingHours>().AreWorkingHours;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (frame == 0)
        {
            checkpoint("opening");
            opening = field.Revision;
            deadline = Time.realtimeSinceStartup + (late ? 240 : 150);
            station = entities.Entities.Select(e => e.GetComponent<WardenStation>()).Single(s => s && s.Operational);
            worker = station.Workplace.AssignedWorkers.Single();
            tree = entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b => b && b.Positioned &&
                b.Coordinates == new Vector3Int(65, 56, 16) && b.GetComponent<TemplateSpec>().TemplateName == "Oak");
            selection.Select(station.GetComponent<BlockObject>());
            camera.RestoreState(new CameraState(new Vector3(67, 16, 67), -2.8f, 9, 48));
        }
        if (Time.realtimeSinceStartup > deadline || clock.DayNumber != 216)
            throw new InvalidDataException("Missed shift change");
        if (mode is "closure" or "closure-before")
        {
            if (!ObserveClosure()) return;
            Finish("after-closure");
            return;
        }
        if (ignition is long start)
        {
            ExtendWatch(field.Revision - start);
            if (trial == "idle" && !sawFlames && field.Revision >= start + 2)
            {
                var renderer = Renderer;
                var args = new uint[4];
                Member<ComputeBuffer>(renderer, "_flameArgsBuffer").GetData(args);
                if (Member<bool>(renderer, "_suspended") || args[1] == 0)
                    throw new InvalidDataException("Oak ignition did not wake the flame draw");
                Debug.Log($"SHIFT_RENDER flames={args[1]}");
                sawFlames = true;
            }
            if (!focused && CheckCutaway && field.Revision >= start + 5)
                throw new InvalidDataException($"Missed warning post={showFire?.panel != null}");
            if (!focused && field.Revision > start && showFire?.panel != null &&
                (!CheckCutaway || focus.WarningVisible(showFire)) &&
                showFire.resolvedStyle.display == DisplayStyle.Flex && showFire.worldBound.width > 0)
            {
                var watch = showFire.parent.Q<Label>("WildfireWardenStatus");
                if (watch.text == loc.T("Wildfire.Warden.NoFire") || watch.text == loc.T("Wildfire.Warden.OutOfRange"))
                    throw new InvalidDataException("Station denies the fire shown by its locator");
                Debug.Log($"SHIFT_WATCH age={field.Revision-start} status={watch.text}");
                focused = true;
                if (CheckCutaway) focus.CheckWarning();
                using var click = EventBase<NavigationSubmitEvent>.GetPooled();
                click.target = showFire;
                showFire.SendEvent(click);
                if (CheckCutaway) focus.Record("station");
                Debug.Log($"SHIFT_FOCUS age={field.Revision-start} target={camera.Target} label={showFire.text}");
                Capture("focused");
            }
            if (CheckCutaway && focused && focus.Centered(field.Revision - start)) Capture("revealed");
            var phase = worker.GetComponent<WardenExecutor>().Phase;
            var current = $"hours={Working} phase={phase}";
            if (current != prior) Debug.Log($"SHIFT_RUN age={field.Revision - start} {current}");
            prior = current;
            if (mode != "night")
            {
                int stock = station.Inventory.AmountInStock(WardenEquipment.WaterId);
                bool loaded = worker.GetComponent<WardenEquipment>().Loaded;
                if (water != (stock, loaded))
                    Debug.Log($"SHIFT_WATER age={field.Revision-start} stock={stock} loaded={loaded}");
                water = (stock, loaded);
            }
            if (followTank && focused) InspectTank(phase);
            if (field.Revision - start < 60) return;
            speed.ChangeSpeed(0);
            if (speed.CurrentSpeed != 0) return;
            if (trial == "late-reopen" && station.Workplace.AssignedWorkers.Single() != worker)
                throw new InvalidDataException("A different Warden took over the second shift");
            if (focused)
                Debug.Log($"SHIFT_END visible={showFire.panel != null && showFire.resolvedStyle.display == DisplayStyle.Flex}");
            Finish("after-fire");
            return;
        }
        switch (++frame)
        {
            // In the posts trial, compare both buttons before and after the
            // five units are withheld at frame 10. The clock remains paused.
            case 3 when posts != null: posts.Show(true); break;
            case 5 when posts != null: posts.OpenRisk(); break;
            case 8 when posts != null: if (!posts.Visit(true)) frame--; break;
            case 9 when posts != null:
                if (!posts.Centered(station.GetComponent<BlockObject>(), "Watch")) frame--;
                break;
            case 12 when posts != null: if (!posts.Visit(false)) frame--; break;
            case 16 when posts != null:
                if (!posts.Centered(station.GetComponent<BlockObject>(), "Check")) { frame--; break; }
                Capture("risk");
                break;
            case 18 when posts != null: posts.Show(false); break;
            // Allow ordinary daytime work before the same oak review.
            case 5 when mode == "standby": speed.ChangeSpeed(1); break;
            // Unity delta time is zero while paused. Let the normal clock
            // run until the restored field fades. An independent save here
            // would invalidate the settled read before we trigger the alarm.
            case 6 when trial == "idle":
                if (!Working) throw new InvalidDataException("Renderer still busy at shift end");
                if (!Member<bool>(Renderer, "_suspended")) { frame--; break; }
                speed.ChangeSpeed(0);
                break;
            case 6 when mode == "standby":
                if (field.Revision - opening < (late ? 26 : 12)) { frame--; break; }
                speed.ChangeSpeed(0);
                break;
            case 9 when late:
                // Preserve the same staged opening and shift clock on both
                // sides before withholding only the five units in the store.
                if (!Working || speed.CurrentSpeed != 0 || field.Revision != opening + 26)
                    throw new InvalidDataException("Missed the late watch");
                checkpoint("late-watch");
                break;
            case 10 when mode == "empty" || trial == "late-empty" || ExtensionAge.HasValue:
                // Withhold the station reserve only in this disposable copy.
                // No one is assigned a task and all deliveries use the district.
                station.Inventory.TakeExisting(new GoodAmount(WardenEquipment.WaterId, 5));
                checkpoint("empty-station");
                break;
            case 14 when trial == "idle":
                if (!Member<bool>(Renderer, "_suspended")) throw new InvalidDataException("Lost idle renderer");
                Debug.Log($"SHIFT_RENDER sleeping={field.Revision - opening}");
                break;
            case 14 when trial == "standby": checkpoint("before-alarm"); break;
            case 20: Inspect(false); break;
            case 35: Capture("day"); break;
            case 40: Decide(mode is "day" or "standby" or "resume" or "empty"); break;
            case 50: speed.ChangeSpeed(2); break;
            case 51:
                if (Working) { frame--; break; }
                speed.ChangeSpeed(0);
                break;
            case 59: checkpoint("after-shift"); break;
            case 70: Inspect(true); break;
            case 85: Capture("night"); break;
            case 90: Decide(mode == "night"); break;
            case 100: Finish("after-cancel"); break;
        }

        void Decide(bool confirm)
        {
            if (!confirm) { dialog.OnUICancelled(); return; }
            ignition = field.Revision;
            dialog.OnUIConfirmed();
            if (CheckCutaway) focus.HideOak();
            speed.ChangeSpeed(1);
        }

        void Finish(string tag)
        {
            checkpoint(tag);
            dispatches.Finish();
            quit();
        }
    }

    // Follow one real trip without changing the worker's job or its timing.
    private void ExtendWatch(long age)
    {
        if (extended || ExtensionAge is not int scheduled || age < scheduled) return;
        // Match the ordinary working hours control. Leave the worker,
        // water deliveries and station on the native schedule.
        bool onShift = trial == "late-extra";
        if (Working != onShift || age != scheduled || Mathf.RoundToInt(hours.WorkedPartOfDay * 24) != 16)
            throw new InvalidDataException("Missed the scheduled workday change");
        if (!onShift)
        {
            var status = Member<Label>(panel, "_status");
            if (status.panel == null || status.worldBound.width <= 0 || status.text != loc.T("Wildfire.Warden.OffDuty") ||
                station.Workplace.AssignedWorkers.Single() != worker || !station.Operational ||
                station.Inventory.AmountInStock(WardenEquipment.WaterId) != 5 || worker.GetComponent<WardenEquipment>().Loaded)
                throw new InvalidDataException("Expected the same off-duty Warden and a stocked station");
        }
        hours.WorkedPartOfDay = 17f / 24;
        extended = true;
        Debug.Log($"SHIFT_EXTEND age={age} hours={Mathf.RoundToInt(hours.WorkedPartOfDay * 24)}");
    }

    private void InspectTank(WardenPhase phase)
    {
        if (tankStage == 4)
        {
            if (++settled == 6) selection.Select(station.GetComponent<BlockObject>());
            return;
        }
        if (tankStage == 0)
        {
            if (phase != WardenPhase.Approaching) return;
            tankPanel = showFire.panel.visualTree;
            selection.Select(worker.GetComponent<EntityComponent>());
            tankStage++;
            return;
        }
        var expected = tankStage switch { 1 => WardenPhase.Approaching, 2 => WardenPhase.Returning, _ => WardenPhase.Idle };
        if (phase != expected) return;
        if (++settled == 1)
            camera.RestoreState(new CameraState(worker.GetComponent<CharacterModel>().Position, -3f, 4, 38));
        if (settled < 5) return;
        var duty = tankPanel.Q<Label>("WildfireBrigadeDuty");
        var cargo = tankPanel.Q<Label>("GoodCarrierFragment");
        string label = duty.parent.resolvedStyle.display == DisplayStyle.Flex ? duty.text : "hidden";
        string freight = cargo.resolvedStyle.visibility == Visibility.Hidden &&
            cargo.resolvedStyle.position == Position.Absolute ? "hidden" : cargo.text;
        bool loaded = worker.GetComponent<WardenEquipment>().Loaded;
        Debug.Log($"SHIFT_TANK phase={phase} loaded={loaded} cargo={freight} duty={label}");
        Capture($"tank-{phase}");
        settled = 0;
        tankStage++;
    }

    private bool ObserveClosure()
    {
        if (++frame == 20)
        {
            // Heat the three layers of this station’s footprint together
            // so lateral diffusion cannot drain a single hot cell before sampling.
            var grid = new Wildfire.Core.FireGrid(128, 128, 33);
            for (int z = 16; z <= 18; z++)
            for (int y = 65; y <= 67; y++)
            for (int x = 65; x <= 67; x++)
                runtime.RegisterChange(new Wildfire.Core.FireSimChange(grid.ToIndex(x, y, z), SetHeat: 15));
            speed.ChangeSpeed(2);
        }
        if (frame < 10) return false;
        var status = Member<Label>(panel, "_status");
        var fire = station.GetComponent<OwnedStructureFireStatus>();
        bool Flag(string name) => (bool)typeof(OwnedStructureFireStatus)
            .GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fire);
        string current = $"open={station.GetComponent<BlockableObject>().IsUnblocked} paused={station.GetComponent<PausableBuilding>().Paused} " +
            $"hot={Flag("Dangerous")} damaged={Flag("Damaged")} operational={station.Operational} " +
            $"staff={station.Workplace.NumberOfAssignedWorkers} status={status.text}";
        if (prior != current)
        {
            Debug.Log($"SHIFT_CLOSURE age={field.Revision-opening} {current}");
            prior = current;
            settled = 0;
        }
        if (++settled == 5)
        {
            if (status.panel == null || status.worldBound.width <= 0)
                throw new InvalidDataException("Station panel hidden");
            Debug.Log($"SHIFT_STABLE age={field.Revision-opening} {current}");
            Capture($"station-{frame}");
        }
        if (field.Revision - opening < 20) return false;
        speed.ChangeSpeed(0);
        return speed.CurrentSpeed == 0;
    }

    private void Inspect(bool offDuty)
    {
        var status = (Label)typeof(WardenStationFragment).GetField("_status",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(panel);
        if (status.panel == null || status.worldBound.width <= 0 || station.Workplace.AssignedWorkers.Single() != worker ||
            !station.Operational || Working == offDuty || (status.text == loc.T("Wildfire.Warden.OffDuty")) != offDuty)
            throw new InvalidDataException("Unexpected Warden status " + status.text);
        if (status.parent.Q<Label>("WildfireWardenIncoming") != null)
            Debug.Log("SHIFT supplies=" + StationSupplies.Read(status.parent, station));
        showFire = status.parent.Q<Button>("WildfireShowFire");
        if (showFire != null && showFire.resolvedStyle.display != DisplayStyle.None)
            throw new InvalidDataException("Fire locator appeared before ignition");
        dialog = burn.OpenReview(tree);
        string text = string.Join(" ", dialog.GetPanel().Query<Label>().ToList().Select(l => l.text));
        Debug.Log($"SHIFT hours={Working} status={status.text} review={text.Replace("\n", " | ")}");
        if (!text.Contains(loc.T("Wildfire.Burn.Sites", 1, 0)) ||
            text.Contains(loc.T("Wildfire.Burn.Unstaffed", 1)) ||
            text.Contains(loc.T("Wildfire.Burn.OffDuty", 1)) != offDuty)
            throw new InvalidDataException("Burn review missed staffing change");
    }

    private static void Capture(string tag) =>
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, tag + ".png"));
}
