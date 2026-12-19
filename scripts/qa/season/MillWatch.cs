using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.Automation;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.MechanicalSystem;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using Timberborn.TimeSystem;
using Timberborn.Workshops;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Observe a single player order in the cooled district. Leave power, labor and deliveries alone.
public sealed class MillWatch(EntityRegistry entities, EntitySelectionService selection, CameraService camera,
    StructureRecoveryFragment panel, ILoc loc)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private readonly string mode = File.Exists(FileAt("mill")) ? File.ReadAllText(FileAt("mill")) : null;
    public bool Active => mode != null;
    public bool WireDone => mode == "engine-wire" && frame == 34;
    public bool Finished => Active && (Engine ? printed : built);
    private bool Engine => mode.StartsWith("engine");
    private bool Press => mode.StartsWith("press");
    private bool Resume => mode.EndsWith("-resume");
    private Vector3Int Position => Engine ? new(98, 70, 5) : Press ? new(97, 73, 5) : new(84, 63, 5);
    private int frame;
    private BlockObject site;
    private bool delivered, built, printed;
    private Manufactory press;

    private BlockObject FindSite()
    {
        string template = Engine ? "GeothermalEngine.Folktails" : Press ? "PrintingPress.Folktails" : "PaperMill.Folktails";
        return Find(template, Position);
    }

    private BlockObject Find(string template, Vector3Int position) =>
        entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b => b && b.Positioned &&
            !b.IsPreview && b.Coordinates == position && b.GetComponent<TemplateSpec>().TemplateName == template);

    private T Control<T>(string name) => (T)typeof(StructureRecoveryFragment).GetField(name, Private).GetValue(panel);

    private void Report(string stage)
    {
        var machine = site.GetComponent<Manufactory>();
        var node = site.GetComponent<MechanicalNode>();
        var links = node.Transputs.Where(t => t.Connected && t.ConnectedNode.Graph == node.Graph)
            .Select(t => t.ConnectedNode.GetComponent<EntityComponent>().EntityId).OrderBy(id => id);
        if (Engine)
        {
            var consumer = press.GetComponent<MechanicalNode>();
            Debug.Log($"ENGINE {stage} output={node.Actuals.PowerOutput} shared={node.Graph != null && node.Graph == consumer.Graph} " +
                $"books={press.Inventory.AmountInStock("Book")} links={string.Join(",", links)}");
        }
        else Debug.Log($"MILL {stage} recipe={machine.CurrentRecipe?.Id} progress={machine.ProductionProgress} links={string.Join(",", links)}");
    }

    private void Submit() => typeof(StructureRecoveryFragment).GetMethod("Rebuild", Private).Invoke(panel, null);

    private void Wire(Action<string> checkpoint)
    {
        var station = Find("WeatherStation.Folktails", new(37, 112, 14)).GetComponent<Automator>();
        var input = site.GetComponent<Automatable>();
        var button = Control<Button>("_button");
        if (input.IsAutomated || !button.enabledInHierarchy) throw new InvalidDataException("Expected an available engine order");
        input.SetInput(station);
        panel.UpdateFragment();
        string warning = loc.T("Wildfire.Recovery.Wired");
        if (button.enabledInHierarchy || Control<Label>("_result").text != warning)
            throw new InvalidDataException("Missing automation warning");
        // A stale click must still be safe even if the panel has not yet disabled the button.
        Submit();
        if (Control<Label>("_result").text != warning || !site.IsFinished || input.Input != station)
            throw new InvalidDataException("Unsafe automation refusal");
        checkpoint("wired");
    }

    private void Order(Action<string> checkpoint)
    {
        var button = Control<Button>("_button");
        var original = site.GetComponent<EntityComponent>().EntityId;
        Debug.Log($"MILL price={Control<Label>("_description").text} blocker={Control<Label>("_result").text}");
        if (!site.IsFinished || Control<EntityComponent>("_entity")?.EntityId != original ||
            button.panel == null || !button.enabledInHierarchy || button.resolvedStyle.display == DisplayStyle.None)
            throw new InvalidDataException("Missing workshop recovery action");
        Report("before");
        Submit();
        string result = Control<Label>("_result").text;
        if (result != loc.T("Wildfire.Recovery.Started")) throw new InvalidDataException(result);
        site = FindSite();
        if (site.GetComponent<EntityComponent>().EntityId == original || !site.IsUnfinished ||
            !site.GetComponent<ConstructionSite>().Inventory.IsEmpty)
            throw new InvalidDataException("Expected an empty new workshop site");
        checkpoint("ordered");
        selection.Select(site);
    }

    public void Sample(Action<string> checkpoint, SpeedManager speed)
    {
        if (++frame == 1)
        {
            site = FindSite();
            if (Engine) press = Find("PrintingPress.Folktails", new(97, 73, 5)).GetComponent<Manufactory>();
            camera.RestoreState(new CameraState(new Vector3(Position.x, 6, Position.y), .4f, 9, 62));
            selection.Select(site);
            delivered = Resume;
            if (Resume && !site.IsUnfinished) throw new InvalidDataException("Expected an unfinished workshop");
        }
        if (mode == "engine-wire")
        {
            if (frame == 14) Wire(checkpoint);
            if (frame == 24) FrameWatch.Screenshot(FileAt("wired.png"));
            if (frame == 28) site.GetComponent<Automatable>().SetInput(null);
            if (frame == 34) checkpoint("disconnected");
        }
        else if (frame == 24) FrameWatch.Screenshot(FileAt("before.png"));
        if (frame == 34 && !Resume) Order(checkpoint);
        if (frame == 50) speed.ChangeSpeed(3);
        if (frame <= 50 || Finished) return;
        if (built)
        {
            if (press.Inventory.AmountInStock("Book") == 0) return;
            printed = true;
            Report("printed");
            checkpoint("printed");
            selection.Select(press);
            speed.ChangeSpeed(3);
            return;
        }
        if (!site.IsFinished)
        {
            if (delivered || site.GetComponent<ConstructionSite>().Inventory.IsEmpty) return;
            delivered = true;
            checkpoint("delivery");
            speed.ChangeSpeed(3);
            return;
        }
        if (!delivered) throw new InvalidDataException("Missed the first delivery");
        built = true;
        Report("built");
        checkpoint("built");
        FrameWatch.Screenshot(FileAt("built.png"));
        speed.ChangeSpeed(3);
    }
}
