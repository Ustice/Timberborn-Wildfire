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
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

// Two player orders on existing damage in the same cold district. No edits to stock, labor or priority.
public sealed class ShaftWatch(EntityRegistry entities, EntitySelectionService selection, CameraService camera,
    StructureRecoveryFragment panel, ILoc loc, WarehouseFarm farm)
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static string FileAt(string name) => Path.Combine(GroveDrill.Directory, name);
    private readonly string mode = File.Exists(FileAt("shaft")) ? File.ReadAllText(FileAt("shaft")) : null;
    public bool Active => mode != null;
    private int frame;
    private BlockObject site;
    private Guid original;
    private bool built;
    private MechanicalNode left;
    private MechanicalNode right;
    private (int Logs, int Planks, int Gear)? lastStock;

    private BlockObject Shaft(int x, int y, int z) => entities.Entities.Select(e => e.GetComponent<BlockObject>())
        .Single(b => b && b.Positioned && !b.IsPreview && b.Coordinates == new Vector3Int(x, y, z) &&
            b.GetComponent<TemplateSpec>().TemplateName == "VerticalPowerShaft.Folktails");

    private static Guid Id(BlockObject block) => block.GetComponent<EntityComponent>().EntityId;
    private T Control<T>(string name) => (T)typeof(StructureRecoveryFragment).GetField(name, Private).GetValue(panel);

    private void Select(int x, int y, int z)
    {
        camera.RestoreState(new CameraState(new Vector3(x + .5f, z + 1, y + .5f), .4f, 8, 65));
        site = Shaft(x, y, z);
        original = Id(site);
        selection.Select(site);
    }

    private void CheckAccess(bool connected)
    {
        string label = Control<Label>("_description").text;
        bool warned = label.Contains(loc.T("Wildfire.Recovery.NoAccess"));
        Debug.Log($"SHAFT no access warning={warned} expected={!connected}");
        if (Control<EntityComponent>("_entity")?.EntityId != original || warned == connected)
            throw new InvalidDataException("Incorrect district access guidance");
    }

    private void Order(string expected)
    {
        var button = Control<Button>("_button");
        if (Control<EntityComponent>("_entity")?.EntityId != original || button.panel == null ||
            !button.enabledInHierarchy || button.resolvedStyle.display == DisplayStyle.None || !site.IsFinished)
            throw new InvalidDataException("No recovery action on the selected shaft");
        Debug.Log($"SHAFT price={Control<Label>("_description").text}");
        typeof(StructureRecoveryFragment).GetMethod("Rebuild", Private).Invoke(panel, null);
        var result = Control<Label>("_result").text;
        Debug.Log($"SHAFT result={result}");
        if (result != expected)
            throw new InvalidDataException("Unexpected shaft order result");
    }

    private bool Connected()
    {
        var node = site.GetComponent<MechanicalNode>();
        return node.Graph != null && left.Graph == node.Graph && right.Graph == node.Graph &&
            node.Transputs.Any(t => t.Connected && t.ConnectedNode == left) &&
            node.Transputs.Any(t => t.Connected && t.ConnectedNode == right);
    }

    private void SelectSpan()
    {
        Select(96, 62, 6);
        left = Shaft(95, 62, 6).GetComponent<MechanicalNode>();
        right = Shaft(97, 62, 6).GetComponent<MechanicalNode>();
    }

    private void Reopen(Action<string> checkpoint, SpeedManager speed, Action quit, long revision)
    {
        if (++frame == 1) SelectSpan();
        if (frame == 24) speed.ChangeSpeed(1);
        if (frame > 600) throw new TimeoutException("Missing first dispatch");
        if (revision == 0) return;
        if (revision != 1 || !site.IsFinished || !Connected() ||
            Control<EntityComponent>("_entity")?.EntityId != original ||
            Control<VisualElement>("_root").resolvedStyle.display != DisplayStyle.None)
            throw new InvalidDataException("Lost the completed connection or offered a duplicate order");
        checkpoint("reconciled");
        Debug.Log("SHAFT finished connection restored");
        if (mode == "reopen") quit();
        else farm.Start(mode, checkpoint, speed);
    }

    public void Sample(Action<string> checkpoint, SpeedManager speed, Action quit, long revision)
    {
        if (farm.Started) { farm.Sample(checkpoint, speed); return; }
        if (mode == "carrot-resume") { farm.Start(mode, checkpoint, speed); return; }
        if (mode is "reopen" or "carrot" or "carrot-control")
        {
            Reopen(checkpoint, speed, quit, revision);
            return;
        }
        switch (++frame)
        {
            case 1: Select(98, 65, 5); break;
            case 22:
                CheckAccess(false);
                FrameWatch.Screenshot(FileAt("unreachable.png"));
                break;
            case 33: Select(97, 62, 5); break;
            case 56:
                var upper = Shaft(97, 62, 6);
                var name = loc.T(upper.GetComponent<LabeledEntitySpec>().DisplayNameLocKey);
                var warning = loc.T("Wildfire.Recovery.Supports", name);
                if (Control<Button>("_button").text != loc.T("Wildfire.Recovery.CheckSupports") ||
                    Control<Label>("_result").text != warning)
                    throw new InvalidDataException("Expected the supported shaft to be named before rechecking");
                Order(warning);
                if (Id(Shaft(97, 62, 5)) != original) throw new InvalidDataException("Shaft stack disturbed");
                checkpoint("refused");
                break;
            case 67: FrameWatch.Screenshot(FileAt("refusal.png")); break;
            case 76:
                SelectSpan();
                break;
            case 97:
                CheckAccess(true);
                if (!Connected()) throw new InvalidDataException("Source shaft missing its neighbors");
                FrameWatch.Screenshot(FileAt("before.png"));
                break;
            case 106:
                Order(loc.T("Wildfire.Recovery.Started"));
                site = Shaft(96, 62, 6);
                if (Id(site) == original || !site.IsUnfinished || !site.GetComponent<ConstructionSite>().Inventory.IsEmpty)
                    throw new InvalidDataException("Expected a fresh empty shaft order");
                checkpoint("ordered");
                selection.Select(site);
                break;
            case 122: FrameWatch.Screenshot(FileAt("site.png")); break;
            case 130: speed.ChangeSpeed(3); break;
        }
        if (frame <= 130 || built) return;
        if (!site.IsFinished)
        {
            var stock = site.GetComponent<ConstructionSite>().Inventory;
            var now = (stock.AmountInStock("Log"), stock.AmountInStock("Plank"), stock.AmountInStock("Gear"));
            if (now != lastStock) Debug.Log($"SHAFT stock logs, planks, gear {now}");
            lastStock = now;
            return;
        }
        if (!Connected()) return;
        built = true;
        Debug.Log("SHAFT replacement connected on both sides");
        checkpoint("built");
        speed.ChangeSpeed(3);
        FrameWatch.Screenshot(FileAt("built.png"));
    }
}
