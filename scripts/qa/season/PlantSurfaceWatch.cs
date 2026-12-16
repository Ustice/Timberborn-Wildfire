using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
using UnityEngine;

namespace Wildfire.Research;

// Inspect the actual renderer slots. Reading Renderer.material would itself create a copy.
public sealed class PlantSurfaceWatch(EntityRegistry entities, CameraService camera)
{
    public bool Active { get; } = File.Exists(Path.Combine(GroveDrill.Directory, "plant-surfaces"));
    private int frame;

    public void Observe(Action<string> checkpoint, Action quit)
    {
        switch (++frame)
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

    private void Inspect()
    {
        var slots = new List<string>();
        foreach (var entity in entities.Entities)
        {
            if (entity.GetComponent<TemplateSpec>()?.TemplateName != "Pine") continue;
            var block = entity.GetComponent<BlockObject>();
            foreach (var renderer in block.Transform.GetComponentsInChildren<Renderer>(true))
            foreach (var m in renderer.sharedMaterials)
            {
                if (!m || !m.name.EndsWith(" Wildfire Burned", StringComparison.Ordinal)) continue;
                bool visible = renderer.gameObject.activeInHierarchy && renderer.enabled;
                string name = m.name.Replace(" Wildfire Burned", "");
                slots.Add($"{entity.EntityId:N}\t{visible}\t{name}\t{m.GetEntityId()}\t{m.mainTexture?.GetEntityId()}");
            }
        }
        File.WriteAllLines(Path.Combine(GroveDrill.Directory, "plant-materials.tsv"), slots);
    }

    private static void Capture(string name) =>
        FrameWatch.Screenshot(Path.Combine(GroveDrill.Directory, name + ".png"));
}
