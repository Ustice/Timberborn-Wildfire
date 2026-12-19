using System.IO;
using System.Linq;
using System.Reflection;
using System;
using Timberborn.BlockSystem;
using Timberborn.BuilderPrioritySystem;
using Timberborn.Buildings;
using Timberborn.CameraSystem;
using Timberborn.ConstructionSites;
using Timberborn.Coordinates;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.PrioritySystem;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using UnityEngine.UIElements;
using UnityEngine;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Observe one order at dawn. Workers, supply routes and construction run unmodified.
public sealed class PlatformWatch(EntityRegistry entities, EntitySelectionService selection,
    CameraService camera, StructureRecoveryFragment panel, ConstructionFactory construction,
    TemplateNameMapper templates, BlockValidator validator, ILoc loc, FireSafetyField field)
{
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private readonly string mode = File.Exists(FileAt("platform")) ? File.ReadAllText(FileAt("platform")) : null;
    public bool Active => mode != null;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private int frame;
    private Guid original;
    private BlockObject site;
    private string last;
    private int captureFrame;
    private bool supplied;
    private bool RestartingOrder => mode is "reload" or "priority";

    private BlockObject Deck() => entities.Entities.Select(e => e.GetComponent<BlockObject>())
        .Single(b => b && b.Positioned && !b.IsPreview && b.Coordinates == new Vector3Int(66, 53, 15) &&
            b.GetComponent<TemplateSpec>().TemplateName == "Platform.IronTeeth");

    private T Control<T>(string name) => (T)typeof(StructureRecoveryFragment).GetField(name, Private).GetValue(panel);
    private static Guid Id(BlockObject b) => b.GetComponent<EntityComponent>().EntityId;

    private void AddPath()
    {
        var blueprint = templates.GetTemplate("Path").Blueprint;
        var placement = new Placement(site.Coordinates + new Vector3Int(0, 0, 1), Orientation.Cw0, default);
        if (!validator.BlocksValid(blueprint.Specs.OfType<BlockObjectSpec>().Single(), placement))
            throw new InvalidDataException("Cannot place the support test path");
        construction.CreateAsFinished(new EntitySetup.Builder(blueprint), placement);
    }

    private void ResumeMill()
    {
        var mill = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Single(b => b && b.Positioned && !b.IsPreview && b.IsFinished &&
                b.GetComponent<TemplateSpec>().TemplateName == "IndustrialLumberMill.IronTeeth");
        var pause = mill.GetComponent<PausableBuilding>();
        if (!pause.Paused) throw new InvalidDataException("Expected a paused mill");
        pause.Resume();
        if (pause.Paused) throw new InvalidDataException("Could not restart the mill");
        Debug.Log("PLATFORM mill resumed");
    }

    private bool VerifyCompletion(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        if (!site.IsFinished || frame > 600) throw new InvalidDataException("Completion lost on reload");
        if (frame == 16) speed.ChangeSpeed(1);
        if (field.Revision > 0 && captureFrame == 0)
        {
            checkpoint("reconciled");
            captureFrame = frame + 12;
        }
        if (captureFrame == 0) return true;
        if (frame == captureFrame) FrameWatch.Screenshot(FileAt("reconciled.png"));
        if (frame == captureFrame + 8) { Debug.Log("PLATFORM completion verified"); quit(); }
        return true;
    }

    private void Prepare()
    {
        camera.RestoreState(new CameraState(new Vector3(66.5f, 16, 53.5f), .4f, 8, 65));
        site = Deck();
        original = Id(site);
        if (mode == "supported") AddPath();
        selection.Select(site);
        if (!RestartingOrder) return;
        if (!site.IsUnfinished || !site.GetComponent<ConstructionSite>().Inventory.IsEmpty)
            throw new InvalidDataException("Lost the unpaid order on reload");
        ResumeMill();
        if (mode == "priority")
        {
            var priority = site.GetComponent<BuilderPrioritizable>();
            priority.SetPriority(Priority.VeryHigh);
            Debug.Log($"PLATFORM priority={priority.Priority}");
        }
    }

    private void CheckPanel(Action<string> checkpoint)
    {
        var button = Control<Button>("_button");
        Debug.Log($"PLATFORM title={button.text} price={Control<Label>("_description").text} enabled={button.enabledInHierarchy}");
        if (Control<EntityComponent>("_entity")?.EntityId != original || button.panel == null ||
            !button.enabledInHierarchy || button.resolvedStyle.display == DisplayStyle.None || !site.IsFinished)
            throw new InvalidDataException("No recovery action on the selected platform");
        if (mode == "supported")
        {
            RequirePathWarning();
            checkpoint("loaded");
        }
        FrameWatch.Screenshot(FileAt("before.png"));
    }

    private void RequirePathWarning()
    {
        var warning = loc.T("Wildfire.Recovery.Supports", loc.T("Building.Path.DisplayName"));
        if (Control<Button>("_button").text != loc.T("Wildfire.Recovery.CheckSupports") ||
            Control<Label>("_result").text != warning)
            throw new InvalidDataException("Expected a named support warning and a read-only recheck");
    }

    private void RequestReplacement(Action<string> checkpoint)
    {
        typeof(StructureRecoveryFragment).GetMethod("Rebuild", Private).Invoke(panel, null);
        Debug.Log($"PLATFORM result={Control<Label>("_result").text}");
        site = Deck();
        if (mode == "supported")
        {
            RequirePathWarning();
            if (Id(site) != original || !site.IsFinished)
                throw new InvalidDataException("Missing structural refusal");
            // Bypass the preview as if the path were built just after selection.
            typeof(StructureRecoveryFragment).GetField("_supporting", Private).SetValue(panel, false);
            typeof(StructureRecoveryFragment).GetMethod("Rebuild", Private).Invoke(panel, null);
            if (Control<Label>("_result").text != loc.T("Wildfire.Recovery.Dependents") ||
                Id(Deck()) != original || !site.IsFinished)
                throw new InvalidDataException("Confirmation failed to independently protect a supported path");
            checkpoint("refused");
            return;
        }
        if (Id(site) == original || !site.IsUnfinished || !site.GetComponent<ConstructionSite>().Inventory.IsEmpty)
            throw new InvalidDataException("Expected a fresh empty replacement");
        checkpoint("ordered");
        selection.Select(site);
    }

    public bool Sample(Action<string> checkpoint, SpeedManager speed, Action quit)
    {
        // Give the selected panel time to lay out before each capture and action.
        if (++frame == 1) Prepare();
        if (mode is "scorch" or "scorch-finished")
        {
            // Let the visual queue drain while the colony stays paused.
            if (frame == 45) selection.Unselect();
            if (frame == 60) FrameWatch.Screenshot(FileAt("unselected.png"));
            if (frame == 70) selection.Select(site);
            if (frame == 90)
            {
                if (mode == "scorch") CheckPanel(checkpoint);
                else FrameWatch.Screenshot(FileAt("paid.png"));
                PlatformSurface.Check(entities, loc, mode == "scorch" ? "damaged" : "paid");
            }
            if (frame == 100 && mode == "scorch") RequestReplacement(checkpoint);
            if (frame == 120)
            {
                if (mode == "scorch")
                {
                    PlatformSurface.Check(entities, loc, "ordered");
                    FrameWatch.Screenshot(FileAt("site.png"));
                }
                checkpoint("inspected");
            }
            if (frame == 130) quit();
            return true;
        }
        if (mode == "finished") return VerifyCompletion(checkpoint, speed, quit);
        if (!RestartingOrder && frame == 16) CheckPanel(checkpoint);
        if (!RestartingOrder && frame == 23) RequestReplacement(checkpoint);
        if (mode == "supported")
        {
            if (frame == 37) FrameWatch.Screenshot(FileAt("refused.png"));
            if (frame == 48) { Debug.Log("PLATFORM refusal verified"); quit(); }
            return true;
        }
        if (frame == 37) FrameWatch.Screenshot(FileAt("site.png"));
        if (frame < 44) return true;
        if (frame == 44) speed.ChangeSpeed(3);
        if (frame == captureFrame) FrameWatch.Screenshot(FileAt(site.IsFinished ? "built.png" : "supply.png"));
        int planks = site.GetComponent<ConstructionSite>().Inventory.AmountInStock("Plank");
        string state = $"finished={site.IsFinished} planks={planks}";
        if (state == last) return false;
        Debug.Log($"PLATFORM {state}");
        last = state;
        if (site.IsFinished || (!supplied && planks > 0))
        {
            supplied = true;
            checkpoint(site.IsFinished ? "built" : "supply");
            captureFrame = frame + 3;
            speed.ChangeSpeed(3);
        }
        return false;
    }
}
