using System;
using System.IO;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Research;

public sealed class SparkFinderWatch(HeatView view, ILevelVisibilityService levels, EntitySelectionService selection,
    FireConditionFragment panel, ILoc loc, SparkWatch sources)
{
    private static readonly string Marker = Path.Combine(GroveDrill.Directory, "heat-view");
    public bool Active { get; } = File.Exists(Marker) && File.ReadAllText(Marker) == "sparks";
    private int frame;
    private Toggle toggle;
    private VisualElement legend;
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        switch (++frame)
        {
            case 1:
                levels.ResetMaxVisibleLevel();
                toggle = (Toggle)typeof(HeatView).GetField("_toggle", Private).GetValue(view);
                legend = (VisualElement)typeof(HeatView).GetField("_legend", Private).GetValue(view);
                toggle.value = true;
                break;
            case 12: Click("LayerRisk"); break;
            case 16: Click("FindPlants"); break;
            case 60: Capture("first"); break;
            case 65: Click("FindPlants"); break;
            case 110: Capture("next"); break;
            case 115: Click("FindWorkshops"); break;
            case 160: Capture("idle"); break;
            case 165: selection.Unselect(); levels.SetMaxVisibleLevel(1); break;
            case 175: Click("FindPlants"); break;
            case 220: Capture("cut"); break;
            case 225: levels.ResetMaxVisibleLevel(); break;
            case 234: Click("FindPlants"); break;
            case 278: Capture("restored"); break;
            case 285: sources.OpenBakeryOutput(); break;
            case 293: Click("FindWorkshops"); break;
            case 336: Capture("bakery"); break;
            case 341: sources.RestoreBakeryOutput(); Click("FindPlants"); selection.Unselect(); break;
            case 355: CheckCancelled("selection"); Click("FindPlants"); levels.SetMaxVisibleLevel(1); break;
            case 375: CheckCancelled("cutaway"); Click("FindPlants"); Click("LayerHeat"); break;
            case 390: CheckCancelled("tab"); Click("LayerRisk"); break;
            case 400: Click("FindPlants"); toggle.value = false; break;
            case 410: CheckCancelled("close"); levels.ResetMaxVisibleLevel(); break;
            case 420: checkpoint("after-search"); quit(); break;
        }
    }

    private void CheckCancelled(string reason)
    {
        if (selection.SelectedObject || legend.Q<Label>("WildfireFindStatus").text != string.Empty)
            throw new InvalidDataException($"Stale search after {reason}");
        Debug.Log($"SEARCH_CANCEL {reason}");
    }

    private void Click(string group)
    {
        var button = legend.Q<Button>("Wildfire" + group);
        if (button?.panel == null || button.worldBound.width <= 0) throw new InvalidDataException("Missing finder");
        using var click = EventBase<NavigationSubmitEvent>.GetPooled();
        click.target = button;
        button.SendEvent(click);
    }

    private void Capture(string tag)
    {
        var block = selection.SelectedObject?.GetComponent<BlockObject>();
        var hint = (Label)typeof(FireConditionFragment).GetField("_spark", Private).GetValue(panel);
        var status = legend.Q<Label>("WildfireFindStatus").text;
        string text = block && hint.resolvedStyle.display == DisplayStyle.Flex ? hint.text : "hidden";
        string target = block ? block.GetComponent<TemplateSpec>().TemplateName + " " + block.Coordinates : "none";
        Debug.Log($"FINDER {tag} top={levels.MaxVisibleLevel} target={target} status={status} hint={text}");
        if (tag == "idle" && status != loc.T("Wildfire.Find.NoWorkshop"))
            throw new InvalidDataException("Expected no workshop risks with full output");
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, tag + ".png"));
    }
}
