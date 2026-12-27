using System;
using System.IO;
using System.Linq;
using Timberborn.BatchControl;
using Timberborn.SingletonSystem;
using Wildfire.Timberborn.Alerts;
using Wildfire.Timberborn.Runtime;
using Timberborn.BlockSystem;
using Timberborn.CoreUI;
using Timberborn.CameraSystem;
using Timberborn.CharacterNavigation;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.Goods;
using Timberborn.Stockpiles;
using System.Reflection;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Withdraw consent during a review while the clock is stopped. A stale
// confirmation must not commit an order even before the next roster refresh.
public sealed class BellReviewWatch(EntityRegistry entities, EntitySelectionService selection, SpeedManager speed,
    FireSafetyField field, GroveBurn burn, IBatchControlBox workplaces,
    EventBus events, TimberbornFireRuntime runtime, HeatView heat, CameraService camera)
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "bell-review"));
    private readonly string mode = File.Exists(Path.Combine(GroveDrill.Directory, "bell-review"))
        ? File.ReadAllText(Path.Combine(GroveDrill.Directory, "bell-review")) : "";
    private SingleGoodAllower[] tanks;
    private int frame;
    private readonly PostNavigation posts = new(heat, selection);
    private int planning;
    private float surveyDeadline;
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private long opening;
    private BlockObject birch;
    private FireBrigadeWorkplace donor;
    private FireBellStation bell;
    private DialogBox dialog;
    private BatchControlTab tab;

    [OnEvent]
    public void OnShown(BatchControlTabShownEvent shown) => tab = shown.BatchControlTab;

    private Toggle Brigade(EntityComponent building) =>
        tab.GetEntityRows(building).Single().Root.Q<Toggle>("WildfireBrigadeDuty");

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (mode == "consent" && planning < 68)
        {
            CheckRange();
            return;
        }
        if (frame == 0) opening = field.Revision;
        int resume = mode == "storage" ? 120 : 90;
        if (++frame > 600 || frame <= resume && (speed.CurrentSpeed != 0 || field.Revision != opening))
            throw new InvalidDataException("Missed the paused bell review");
        if (frame > resume)
        {
            if (field.Revision <= opening) return;
            // Release packages omit throttled dispatches. Check both the throttle and the live coverage warning.
            var sink = (TimberbornPlayerFireAlertSink)typeof(TimberbornFireRuntime)
                .GetField("_playerFireAlerts", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(runtime);
            var alert = sink.Counters;
            var warning = (Func<int, bool, string>)typeof(TimberbornPlayerFireAlertSink)
                .GetField("_watchWarning", Private).GetValue(sink);
            Debug.Log($"BELL_ALERT tick={alert.LastAlertTick} focus={alert.LastFocusCellIndex} sent={alert.LastNotificationSent} " +
                $"suppressed={alert.LastNotificationSuppressed} warning={warning(alert.LastFocusCellIndex.Value, false)}");
            checkpoint("after-fire");
            quit();
            return;
        }
        if (mode == "water" && frame > 1)
        {
            WaterReview(checkpoint);
            return;
        }
        if (mode == "staff" && frame > 1)
        {
            StaffReview(checkpoint);
            return;
        }
        if (mode == "storage" && frame > 1)
        {
            StorageReview(checkpoint);
            return;
        }
        switch (frame)
        {
            case 1:
                bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b && b.Operational);
                donor = entities.Entities.Single(e => e.GetComponent<TemplateSpec>()?.TemplateName == "Forester.Folktails")
                    .GetComponent<FireBrigadeWorkplace>();
                birch = entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b => b && b.Positioned &&
                    b.Coordinates == new Vector3Int(39, 8, 4) && b.GetComponent<TemplateSpec>().TemplateName == "Birch");
                selection.Select(bell.GetComponent<BlockObject>());
                checkpoint("opening");
                break;
            case 15: Review(); break;
            case 25: Capture("protected"); break;
            case 30:
                dialog.OnUICancelled();
                events.Register(this);
                workplaces.OpenWorkplacesTab();
                break;
            case 35:
                var toggle = Brigade(donor.GetComponent<EntityComponent>());
                if (toggle == null || toggle.value || Brigade(bell.GetComponent<EntityComponent>()) != null)
                    throw new InvalidDataException("Incorrect brigade controls in Workplaces");
                toggle.value = true;
                if (!donor.Volunteers) throw new InvalidDataException("Global duty toggle ignored");
                break;
            case 37: Capture("workplaces"); break;
            case 38:
                ((IPanelController)workplaces).OnUICancelled();
                events.Unregister(this);
                tab = null;
                break;
            case 40: checkpoint("allowed"); Review(); break;
            case 50: Capture("allowed"); break;
            case 55: donor.SetVolunteers(false); dialog.OnUIConfirmed(); break;
            case 65: checkpoint("withdrawn"); Review(); break;
            case 75: dialog.OnUIConfirmed(); break;
            case 90: checkpoint("queued"); speed.ChangeSpeed(1); break;
        }
    }

    private void CheckRange()
    {
        if (speed.CurrentSpeed != 0) throw new InvalidDataException("Planning clock moved");
        var legend = (VisualElement)typeof(HeatView).GetField("_legend", Private).GetValue(heat);
        switch (++planning)
        {
            case 1:
                bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b && b.Operational);
                camera.RestoreState(new CameraState(bell.Transform.position, 3.8f, 1, 68));
                selection.Select(bell.GetComponent<BlockObject>());
                break;
            case 12: Capture("outline"); break;
            case 14: posts.Show(true); break;
            case 20: posts.OpenRisk(); break;
            case 49: if (!posts.Visit(false)) planning--; break;
            case 53:
                if (!posts.Centered(bell.GetComponent<BlockObject>(), "Check")) { planning--; break; }
                if (legend.Q("WildfireRiskKey").resolvedStyle.display != DisplayStyle.Flex)
                    throw new InvalidDataException("Missing coverage key");
                if (Tiles("_check") == 0 || Tiles("_coverage") != 0)
                    throw new InvalidDataException("Post without volunteers appeared ready");
                Capture("risk");
                break;
            case 55:
                Pump().SetVolunteers(true);
                SetBackup(true);
                surveyDeadline = Time.unscaledTime + 5;
                break;
            case 56:
                if (Tiles("_coverage") == 0 || Tiles("_water") == 0)
                {
                    if (Time.unscaledTime > surveyDeadline) throw new InvalidDataException("No staffed water coverage");
                    planning--;
                    return;
                }
                if (Tiles("_check") != 0) throw new InvalidDataException("Stale amber coverage");
                Debug.Log($"BELL_COVERAGE watch={Tiles("_coverage")} water={Tiles("_water")}");
                break;
            case 57: if (!posts.Visit(true)) planning--; break;
            case 59:
                if (!posts.Centered(bell.GetComponent<BlockObject>(), "Watch")) { planning--; break; }
                Capture("watch");
                break;
            case 62:
                posts.Show(false);
                if (Tiles("_coverage") != 0 || Tiles("_water") != 0) throw new InvalidDataException("Stale coverage");
                SetBackup(false);
                Pump().SetVolunteers(false);
                break;
        }

        int Tiles(string name)
        {
            var risk = typeof(HeatView).GetField("_risk", Private).GetValue(heat);
            var layer = risk.GetType().GetField(name, Private).GetValue(risk);
            if (layer is System.Collections.Generic.HashSet<Vector3Int> pickups) return pickups.Count;
            var area = (System.Collections.Generic.HashSet<Vector3Int>)layer.GetType().GetField("_shown", Private).GetValue(layer);
            return area.Count;
        }
    }

    // The forester has no employee. The pump has one adult. Only change
    // the pump's paused state between the second review and confirmation.
    private void StaffReview(Action<string> checkpoint)
    {
        switch (frame)
        {
            case 10: donor.SetVolunteers(true); break;
            case 20: checkpoint("empty"); Review(); break;
            case 30: Capture("empty"); break;
            case 35:
                dialog.OnUICancelled();
                donor.SetVolunteers(false);
                donor = Pump();
                donor.SetVolunteers(true);
                break;
            case 45: checkpoint("staffed"); Review(); break;
            case 55: Capture("staffed"); break;
            case 60:
                donor.GetComponent<PausableBuilding>().Pause();
                dialog.OnUIConfirmed();
                break;
            case 70: checkpoint("paused"); Review(); break;
            case 80: dialog.OnUIConfirmed(); break;
            case 90: checkpoint("queued"); speed.ChangeSpeed(1); break;
        }
    }

    private FireBrigadeWorkplace Pump() =>
        entities.Entities.Single(e => e.GetComponent<TemplateSpec>()?.TemplateName == "WaterPump.Folktails")
            .GetComponent<FireBrigadeWorkplace>();

    // Move consent across the call boundary, then vary only tank permission.
    // Keep the keeper, shore, water stocks and return capacity fixed.
    private void WaterReview(Action<string> checkpoint)
    {
        switch (frame)
        {
            case 10:
                donor = entities.Entities.Where(e => e.GetComponent<TemplateSpec>()?.TemplateName == "LumberjackFlag.Folktails")
                    .Select(e => e.GetComponent<FireBrigadeWorkplace>())
                    .Single(job => job.Workplace.AssignedWorkers.Any());
                donor.SetVolunteers(true);
                SetBackup(true);
                break;
            case 11: CheckRangeAndReview("distant", false); break;
            case 16: Capture("distant"); break;
            case 17:
                donor.SetVolunteers(false);
                donor = Pump();
                donor.SetVolunteers(true);
                dialog.OnUIConfirmed();
                break;
            case 20: CheckRangeAndReview("supplied", true); break;
            case 30: SetBackup(false); dialog.OnUIConfirmed(); break;
            case 40: checkpoint("dry"); Review(); break;
            case 50: Capture("dry"); break;
            case 55: SetBackup(true); dialog.OnUIConfirmed(); break;
            case 65: checkpoint("restored"); Review(); break;
            case 75: dialog.OnUIConfirmed(); break;
            case 90: checkpoint("queued"); speed.ChangeSpeed(1); break;
        }

        void CheckRangeAndReview(string name, bool expected)
        {
            var worker = donor.Workplace.AssignedWorkers.Single();
            var start = worker.GetComponent<Navigator>().CurrentAccessOrPosition();
            float distance = Vector3.Distance(start, bell.Access.Accesses[0]);
            if ((distance <= FireBellStation.ResponseRange) != expected)
                throw new InvalidDataException($"Wrong departure for {name} at {distance} tiles");
            Debug.Log($"BELL_DEPARTURE {name} distance={distance}");
            checkpoint(name);
            Review();
        }
    }

    private void StorageReview(Action<string> checkpoint)
    {
        switch (frame)
        {
            case 10:
                donor = Pump();
                donor.SetVolunteers(true);
                tanks = entities.Entities.Where(e => e.GetComponent<TemplateSpec>()?.TemplateName == "SmallTank.Folktails")
                    .Select(e => e.GetComponent<SingleGoodAllower>()).Where(t => t && t.AllowedGood == "Water")
                    .OrderByDescending(t => t.GetComponent<Stockpile>().Inventory.AmountInStock("Water")).ToArray();
                if (tanks.Length != 4 || tanks[0].GetComponent<Stockpile>().Inventory.AmountInStock("Water") != 30)
                    throw new InvalidDataException("Expected a full water tank");
                break;
            case 20: Review(); break;
            case 30:
                // Close the bell fallback too. Move existing water on this paused
                // copy so that opening the last tank is the only available route.
                var supply = tanks.Last().GetComponent<Stockpile>().Inventory;
                var water = new GoodAmount("Water", FireBellStation.BrigadeLimit);
                if (!supply.HasUnreservedStock(water) || !bell.Returns.IsEmpty)
                    throw new InvalidDataException("Missing water for the full bell fixture");
                supply.TakeExisting(water);
                bell.Returns.GiveExisting(water);
                foreach (var tank in tanks) tank.Disallow();
                dialog.OnUIConfirmed();
                break;
            case 40: checkpoint("closed"); Review(); break;
            case 50: Capture("closed"); break;
            case 55: dialog.OnUICancelled(); SetBackup(true); break;
            case 60: checkpoint("backup"); Review(); break;
            case 70: dialog.OnUICancelled(); SetBackup(false); tanks[0].Allow("Water"); break;
            case 80: checkpoint("full"); Review(); break;
            case 90: dialog.OnUICancelled(); tanks[0].Disallow(); break;
            case 100: Review(); break;
            case 110: dialog.OnUIConfirmed(); break;
            case 120: checkpoint("queued"); speed.ChangeSpeed(1); break;
        }
    }

    private void SetBackup(bool enabled) =>
        typeof(FireBellStation).GetProperty("AllowTankWater", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(bell, enabled);

    private void Review()
    {
        if (!bell.HasKeeper) throw new InvalidDataException("Missing keeper");
        dialog = burn.OpenReview(birch);
        var text = string.Join(" ", dialog.GetPanel().Query<Label>().ToList().Select(l => l.text));
        Debug.Log($"BELL_REVIEW volunteers={donor.Volunteers} review={text.Replace("\n", " | ")}");
    }

    private static void Capture(string tag) =>
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, tag + ".png"));
}
