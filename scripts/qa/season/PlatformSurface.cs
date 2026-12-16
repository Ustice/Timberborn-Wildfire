using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
using Timberborn.StatusSystem;
using Timberborn.Localization;
using UnityEngine;

namespace Wildfire.Research;

// Inspect the actual renderer overrides. The two adjacent burned decks share
// the original atlas, so a global material edit cannot satisfy this check.
internal static class PlatformSurface
{
    internal static void Check(EntityRegistry entities, ILoc loc, string phase)
    {
        var decks = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Where(b => b && b.Positioned && !b.IsPreview && b.Coordinates.z == 15 &&
                b.GetComponent<TemplateSpec>().TemplateName == "Platform.IronTeeth").ToArray();
        Texture atlas = null, charred = null;
        var block = new MaterialPropertyBlock();
        int markers = 0;
        string warning = loc.T("Wildfire.Status.GateDamage");
        foreach (var (x, y) in new[] { (65, 53), (66, 53), (66, 54) })
        {
            var deck = decks.Single(b => b.Coordinates.x == x && b.Coordinates.y == y);
            var model = deck.GetComponent<BuildingModel>();
            bool middle = x == 66 && y == 53;
            bool damaged = !middle || phase == "damaged";
            var warnings = deck.GetComponent<StatusSubject>().ActiveStatuses
                .Where(s => s.StatusDescription == warning && s.IsPriorityStatus && s.IsVisible()).ToArray();
            if (warnings.Length != (damaged ? 1 : 0))
                throw new InvalidDataException($"Platform warning disagrees with damage at {x}, {y}");
            if (warnings.Any(s => s.ShowFloatingIcon)) markers++;
            int full = Inspect(model.FinishedModel, damaged);
            int cutaway = Inspect(model.FinishedUncoveredModel, damaged);
            if (middle && phase == "ordered") Inspect(model.UnfinishedModel, false);
            Debug.Log($"SURFACE {phase} x={x} y={y} owner={deck.GetComponent<EntityComponent>().EntityId} full={full} cutaway={cutaway} charred={damaged}");
        }

        Debug.Log($"SURFACE {phase} markers={markers}");
        if (markers > 1) throw new InvalidDataException("Neighboring platforms have overlapping warnings");
        CheckAtlas(atlas, charred);

        int Inspect(GameObject root, bool expected)
        {
            if (!root) throw new InvalidDataException("Missing platform model");
            int slots = 0;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var material = materials[i];
                    if (!material || !material.name.StartsWith("FactionAtlas.IronTeeth", StringComparison.Ordinal)) continue;
                    slots++;
                    var source = material.GetTexture("_MainTex");
                    if (!atlas) atlas = source;
                    if (!source || source != atlas || source.width != 4096)
                        throw new InvalidDataException("Unexpected shared wood atlas");
                    renderer.GetPropertyBlock(block, i);
                    var overrideTexture = block.GetTexture("_MainTex");
                    if (!expected)
                    {
                        if (overrideTexture) throw new InvalidDataException("New deck inherited damage");
                        continue;
                    }
                    if (!charred) charred = overrideTexture;
                    if (!overrideTexture || overrideTexture != charred || overrideTexture == atlas ||
                        overrideTexture.width != 2048 || overrideTexture.name != "Structure RuntimeBurned")
                        throw new InvalidDataException($"Missing char on {root.name} / {material.name}");
                }
            }
            if (slots == 0 && expected) throw new InvalidDataException($"Missing native wood in {root.name}");
            return slots;
        }
    }

    // Read only two tiny projections in the paused observer. The shipped mod
    // never reads these textures back. Tile numbers follow the 1.1.2.9 blueprint.
    private static void CheckAtlas(Texture normal, Texture burned)
    {
        var before = Sample(normal);
        var after = Sample(burned);
        static int Luma(Color32 c) => (54 * c.r + 183 * c.g + 19 * c.b) / 256;
        bool valid = true;
        for (int tile = 0; tile < 13; tile++)
        {
            int darkened = 0, changed = 0;
            for (int y = 2; y < 30; y++)
            for (int x = 2; x < 30; x++)
            {
                int i = tile % 4 * 32 + x + (tile / 4 * 32 + y) * 128;
                if (Luma(before[i]) > Luma(after[i]) + 8) darkened++;
                if (Math.Abs(before[i].r - after[i].r) > 4 || Math.Abs(before[i].g - after[i].g) > 4 ||
                    Math.Abs(before[i].b - after[i].b) > 4) changed++;
            }
            Debug.Log($"DECK_ATLAS tile={tile} darkened={darkened} changed={changed}");
            valid &= tile is 1 or 4 or 6 ? changed > 700 && darkened > 100 : changed <= 16;
        }
        if (!valid) throw new InvalidDataException("Unexpected faction atlas changes");
    }

    private static Color32[] Sample(Texture texture)
    {
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(128, 128, 0);
        var sample = new Texture2D(128, 128, TextureFormat.RGBA32, false);
        try
        {
            Graphics.Blit(texture, target);
            RenderTexture.active = target;
            sample.ReadPixels(new Rect(0, 0, 128, 128), 0, 0);
            return sample.GetPixels32();
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(sample);
        }
    }
}
