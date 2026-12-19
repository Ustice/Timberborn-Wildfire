using System;
using System.IO;
using System.Linq;
using System.Reflection;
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
    public bool Finished => built;
    private bool Press => mode.StartsWith("press");
    private bool Resume => mode.EndsWith("-resume");
    private Vector3Int Position => Press ? new(97, 73, 5) : new(84, 63, 5);
    private int frame;
    private BlockObject site;
    private bool delivered, built;

    private BlockObject FindSite()
    {
        string template = Press ? "PrintingPress.Folktails" : "PaperMill.Folktails";
        return entities.Entities.Select(e => e.GetComponent<BlockObject>()).Single(b => b && b.Positioned &&
            !b.IsPreview && b.Coordinates == Position && b.GetComponent<TemplateSpec>().TemplateName == template);
    }

    private T Control<T>(string name) => (T)typeof(StructureRecoveryFragment).GetField(name, Private).GetValue(panel);

    private void Report(string stage)
    {
        var machine = site.GetComponent<Manufactory>();
        var node = site.GetComponent<MechanicalNode>();
        var links = node.Transputs.Where(t => t.Connected && t.ConnectedNode.Graph == node.Graph)
            .Select(t => t.ConnectedNode.GetComponent<EntityComponent>().EntityId).OrderBy(id => id);
        Debug.Log($"MILL {stage} recipe={machine.CurrentRecipe?.Id} progress={machine.ProductionProgress} links={string.Join(",", links)}");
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
        typeof(StructureRecoveryFragment).GetMethod("Rebuild", Private).Invoke(panel, null);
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
            camera.RestoreState(new CameraState(new Vector3(Position.x, 6, Position.y), .4f, 9, 62));
            selection.Select(site);
            delivered = Resume;
            if (Resume && !site.IsUnfinished) throw new InvalidDataException("Expected an unfinished workshop");
        }
        if (frame == 24) FrameWatch.Screenshot(FileAt("before.png"));
        if (frame == 34 && !Resume) Order(checkpoint);
        if (frame == 50) speed.ChangeSpeed(3);
        if (frame <= 50 || built) return;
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
