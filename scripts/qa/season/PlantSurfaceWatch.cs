using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.LevelVisibilitySystem;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
using UnityEngine;

namespace Wildfire.Research;

// Inspect the actual renderer slots. Reading Renderer.material would itself create a copy.
public sealed class PlantSurfaceWatch(EntityRegistry entities, CameraService camera, ILevelVisibilityService levels)
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "plant-surfaces"));
    private int frame;
    private bool scar;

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
            case 45: Capture("street"); break;
            case 60: levels.SetMaxVisibleLevel(4); break;
            case 90: Capture("below"); break;
            case 100:
                levels.SetMaxVisibleLevel(9);
                camera.RestoreState(new CameraState(new Vector3(91, 5, 66), .4f, 8, 53));
                break;
            case 140: Capture("near"); break;
            case 165: quit(); break;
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
                camera.RestoreState(new CameraState(new Vector3(70.5f, 5, 80.5f), .4f, 4, 44));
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

    private static void Capture(string name) =>
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, name + ".png"));
}
