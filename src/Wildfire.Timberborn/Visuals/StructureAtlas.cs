using Timberborn.AssetSystem;
using Timberborn.PrefabOptimization;
using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// In an optimized colony a single draw can contain timber, glass and metal.
// Ask the same atlaser that rewrote the mesh UVs where each wood surface went.
// Never generate another faction's atlas or assume a fixed packing order.
public sealed class StructureAtlas
{
    private readonly IAssetLoader _assets;
    private readonly AutoAtlaser _atlaser;

    public StructureAtlas(IAssetLoader assets, AutoAtlaser atlaser)
    {
        _assets = assets;
        _atlaser = atlaser;
    }

    private static readonly string[] Folktails =
        { "BaseWood_Brown", "BaseWood_White", "IrregularPlanks_Brown", "IrregularPlanks_White",
            "IrregularPlanks_Mossy", "ThatchedRoof" };
    private static readonly string[] IronTeeth =
        { "BaseWood_Grey", "IrregularPlanks_Grey", "RoofPlanks" };

    internal static bool IsFaction(Texture source) =>
        source.name is "FactionAtlas.Folktails-MainTex" or "FactionAtlas.IronTeeth-MainTex";

    internal void Paint(Texture source, RenderTexture output, Material baker)
    {
        var regions = Wood(source, output.width);
        if (regions.Count == 0 || output.width != output.height)
            throw new InvalidOperationException("Missing wood regions on faction atlas.");

        // Leave all other tiles at the original color. Build mipmaps only
        // after the selective copies, so cutaways and distant views agree.
        Graphics.Blit(source, output);
        var descriptor = output.descriptor;
        descriptor.useMipMap = false;
        var charred = RenderTexture.GetTemporary(descriptor);
        try
        {
            Graphics.Blit(source, charred, baker);
            foreach (var tile in regions)
                Graphics.CopyTexture(charred, 0, 0, tile.x, tile.y, tile.width, tile.height,
                    output, 0, 0, tile.x, tile.y);
        }
        finally { RenderTexture.ReleaseTemporary(charred); }
    }

    private List<RectInt> Wood(Texture source, int size)
    {
        bool iron = source.name == "FactionAtlas.IronTeeth-MainTex";
        string faction = iron ? "IronTeeth" : "Folktails";
        var regions = new List<RectInt>();
        foreach (string surface in iron ? IronTeeth : Folktails)
        {
            var material = _assets.Load<Material>($"Materials/UberAtlas/Materials/{faction}/{surface}.{faction}");
            Texture Map(string name) => material.GetTexture(name);
            var key = new AutoAtlasKey(Map("_MainTex"), Map("_BumpMap"), Map("_ColorMask"),
                Map("_AmbientOcclusion"), Map("_MetallicGlossMap"), Map("_LightingMap"));
            if (!_atlaser.TryGetAutoAtlasFragment(key, "Wildfire", out var fragment) ||
                fragment.CombinedMainTex != source) continue;
            Vector2Int offset = Vector2Int.RoundToInt(fragment.UVOffset * size);
            Vector2Int scale = Vector2Int.RoundToInt(fragment.UVScale * size);
            regions.Add(new RectInt(offset, scale));
        }
        return regions;
    }
}
