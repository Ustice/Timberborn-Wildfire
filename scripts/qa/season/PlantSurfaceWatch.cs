using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
using Timberborn.UILayoutSystem;
using UnityEngine;

namespace Wildfire.Research;

// Inspect the actual renderer slots. Reading Renderer.material would itself create a copy.
public sealed class PlantSurfaceWatch(EntityRegistry entities, CameraService camera, ILevelVisibilityService levels,
    UIVisibilityManager ui)
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "plant-surfaces"));
    private int frame;
    private bool scar;

    // Use Timberborn's own hide-UI action so status icons leave the view too.
    // Only the observer in a paused disposable settlement calls this.
    private void SetInterface(bool visible)
    {
        if (ui.GUIVisible != visible)
        {
            var toggle = typeof(UIVisibilityManager).GetMethod("ToggleGUIVisibility",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (toggle is null) throw new MissingMethodException("ToggleGUIVisibility");
            toggle.Invoke(ui, null);
        }
        if (ui.GUIVisible != visible) throw new InvalidDataException("Failed to change UI visibility");
        Debug.Log($"SCAR interface={visible}");
    }

    // The dense-map survey predates saved heat marks. Use a later factory
    // fire here, with 522 saved marks across four hundred lowland tiles.
    private void Scar(Action<string> checkpoint, Action quit)
    {
        switch (frame)
        {
            case 1:
                checkpoint("restored");
                camera.RestoreState(new CameraState(new Vector3(91, 5, 66), .4f, 19, 58));
                break;
            case 30:
                if (!ui.GUIVisible) throw new InvalidDataException("Expected the ordinary interface");
                FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, "alerts.png"));
                break;
            case 35: SetInterface(false); break;
            case 45: Capture("street"); break;
            case 60: levels.SetMaxVisibleLevel(4); break;
            case 90: Capture("below"); break;
            case 100:
                levels.SetMaxVisibleLevel(9);
                camera.RestoreState(new CameraState(new Vector3(91, 5, 66), .4f, 8, 53));
                break;
            case 140: Capture("near"); break;
            // Keep the old wide views intact. CameraState takes zoom as
            // its second argument. Changing the third only rotates the shot.
            case 150:
                camera.RestoreState(new CameraState(new Vector3(92, 6.6f, 62), -4.75f, 14, 39));
                break;
            case 190: Capture("timber"); break;
            case 200:
                levels.SetMaxVisibleLevel(16);
                camera.RestoreState(new CameraState(new Vector3(103, 8.8f, 66.5f), -6, -12, 30));
                break;
            case 240: Capture("bark"); break;
            case 250:
                SetInterface(true);
                ScorchAtlasCheck.Folktails(entities);
                break;
            case 258: quit(); break;
        }
    }

    public void Observe(Action<string> checkpoint, Action quit)
    {
        if (++frame == 1) scar = File.ReadAllText(Path.Combine(GroveDrill.Directory, "plant-surfaces")) == "scar";
        if (scar) { Scar(checkpoint, quit); return; }
        switch (frame)
        {
            case 1:
                checkpoint("restored");
                camera.RestoreState(new CameraState(new Vector3(70, 5, 80), .4f, 12, 52));
                break;
            case 30: Capture("grove"); break;
            case 40:
                // The pine at (70,80) is a stump. Its neighbor at (70,81)
                // is a dead sapling with no enabled cuttable yield.
                camera.RestoreState(new CameraState(new Vector3(70.5f, 5.45f, 81), -6, 36, 34));
                break;
            case 70: Capture("close"); break;
            case 90:
                Inspect();
                quit();
                break;
        }
    }

    public void AtDawn()
    {
        string cooling = Path.Combine(GroveDrill.Directory, "cooling");
        if (File.Exists(cooling) && File.ReadAllText(cooling) == "it-spread" &&
            !File.Exists(Path.Combine(GroveDrill.Directory, "waterfalls-post"))) Inspect();
    }

    private void Inspect()
    {
        var slots = new List<string>();
        var blockProperties = new MaterialPropertyBlock();
        foreach (var entity in entities.Entities)
        {
            if (entity.GetComponent<TemplateSpec>()?.TemplateName != "Pine") continue;
            var block = entity.GetComponent<BlockObject>();
            foreach (var renderer in block.Transform.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var m = materials[i];
                    if (!m) continue;
                    renderer.GetPropertyBlock(blockProperties, i);
                    var texture = blockProperties.GetTexture("_MainTex") ?? blockProperties.GetTexture("_BaseMap");
                    bool copy = m.name.EndsWith(" Wildfire Burned", StringComparison.Ordinal);
                    if (copy) texture = m.mainTexture;
                    if (!texture || !texture.name.EndsWith(" RuntimeBurned", StringComparison.Ordinal)) continue;
                    bool visible = renderer.gameObject.activeInHierarchy && renderer.enabled;
                    slots.Add($"{entity.EntityId:N}\t{visible}\t{m.name}\t{m.GetEntityId()}\t{texture.GetEntityId()}");
                }
            }
        }
        File.WriteAllLines(Path.Combine(GroveDrill.Directory, "plant-materials.tsv"), slots);
        var loaded = Resources.FindObjectsOfTypeAll<Material>();
        int copies = loaded.Count(m => m && m.name.EndsWith(" Wildfire Burned", StringComparison.Ordinal));
        Debug.Log($"PLANT_SURFACES loaded={loaded.Length} copies={copies}");
    }

    private void Capture(string name)
    {
        if (scar && ui.GUIVisible) throw new InvalidDataException("Interface visible in " + name);
        var state = camera.GetCurrentState();
        var p = state.Target;
        var screen = Camera.main.WorldToViewportPoint(p);
        if (screen.z <= 0 || Math.Abs(screen.x - .5f) > .08f || Math.Abs(screen.y - .5f) > .08f)
            throw new InvalidDataException("Camera did not settle on " + name);
        Debug.Log(FormattableString.Invariant(
            $"SURFACE {name} target={p.x:R},{p.y:R},{p.z:R} zoom={state.ZoomLevel:R} yaw={state.HorizontalAngle:R} pitch={state.VerticalAngle:R} top={levels.MaxVisibleLevel}"));
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, name + ".png"));
    }
}
