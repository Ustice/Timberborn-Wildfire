using System;
using System.IO;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using UnityEngine;

namespace Wildfire.Research;

internal static class ScorchAtlasCheck
{
    internal static void IronTeeth(Texture original, Texture burned) =>
        Check(original, burned, "DECK_ATLAS", 13, tile => tile is 1 or 4 or 6);

    internal static void Folktails(EntityRegistry entities)
    {
        var block = new MaterialPropertyBlock();
        foreach (var entity in entities.Entities)
        {
            var model = entity.GetComponent<BuildingModel>();
            if (!model || !model.FinishedModel) continue;
            foreach (var renderer in model.FinishedModel.GetComponentsInChildren<MeshRenderer>(true))
                if (CheckFolktailsRenderer(renderer, block)) return;
        }
        throw new InvalidDataException("Missing Folktails scorch override");
    }

    private static bool CheckFolktailsRenderer(MeshRenderer renderer, MaterialPropertyBlock block)
    {
        var materials = renderer.sharedMaterials;
        for (int i = 0; i < materials.Length; i++)
        {
            var material = materials[i];
            if (!material || !material.HasProperty("_MainTex")) continue;
            var original = material.GetTexture("_MainTex");
            if (!original || original.name != "FactionAtlas.Folktails-MainTex") continue;
            renderer.GetPropertyBlock(block, i);
            var burned = block.GetTexture("_MainTex");
            if (!burned || burned.name != "Structure RuntimeBurned") continue;
            Check(original, burned, "SCAR_ATLAS", 15, tile => tile is 0 or 1 or 4 or 5 or 6 or 7);
            return true;
        }
        return false;
    }

    // Read only two tiny projections in the paused observer. The shipped mod
    // never reads these textures back. Tile numbers follow the 1.1.2.9 blueprint.
    private static void Check(Texture normal, Texture burned, string label, int count, Func<int, bool> wood)
    {
        var before = Sample(normal);
        var after = Sample(burned);
        static int Luma(Color32 c) => (54 * c.r + 183 * c.g + 19 * c.b) / 256;
        bool valid = true;
        for (int tile = 0; tile < count; tile++)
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
            Debug.Log($"{label} tile={tile} darkened={darkened} changed={changed}");
            valid &= wood(tile) ? changed > 700 && darkened > 100 : changed <= 16;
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
