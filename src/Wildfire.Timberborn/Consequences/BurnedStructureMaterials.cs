using Timberborn.BlockSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Consequences;

// Keep original materials for the lifetime of the settlement, including rebuilt renderers.
internal sealed class BurnedStructureMaterials
{
    private readonly TimberbornRuntimeBurnedTextureDeriver _textureDeriver;

    private readonly Dictionary<EntityId, Material> _originalsById = new();
    private readonly Dictionary<string, Material> _originalsByName = new(StringComparer.Ordinal);

    internal BurnedStructureMaterials(TimberbornRuntimeBurnedTextureDeriver textureDeriver)
    {
        _textureDeriver = textureDeriver;
    }

    internal int ApplyBurnedTextures(BlockObject blockObject, string textureLabel)
    {
        return blockObject.Transform
            .GetComponentsInChildren<Renderer>(includeInactive: false)
            .Where(IsStructureVisualRenderer)
            .Sum(renderer => ApplyBurnedTextures(renderer, textureLabel));
    }

    internal static bool HasBurnedTextures(BlockObject blockObject)
    {
        return blockObject.Transform
            .GetComponentsInChildren<Renderer>(includeInactive: true)
            .Where(IsStructureVisualRenderer)
            .SelectMany(static renderer => renderer.sharedMaterials)
            .OfType<Material>()
            .Any(IsBurnedMaterial);
    }

    private int ApplyBurnedTextures(Renderer renderer, string textureLabel)
    {
        Material?[] materials = renderer.sharedMaterials;
        Material?[] updatedMaterials = materials
            .Select(material => CreateBurnedMaterialOrOriginal(material, textureLabel))
            .ToArray();
        int updatedMaterialCount = Enumerable.Range(0, materials.Length)
            .Count(index => !ReferenceEquals(materials[index], updatedMaterials[index]));

        if (updatedMaterialCount > 0)
        {
            renderer.sharedMaterials = updatedMaterials;
        }

        return updatedMaterialCount;
    }

    private Material? CreateBurnedMaterialOrOriginal(Material? source, string textureLabel)
    {
        if (source is null || IsBurnedMaterial(source))
        {
            return source;
        }

        if (source.HasProperty("_MainTex") && source.mainTexture is not null)
        {
            Texture2D? burnedTexture = _textureDeriver.DeriveBurnedTexture(source.mainTexture, textureLabel);
            if (burnedTexture is not null)
            {
                return CreateBurnedMaterial(source, burnedTexture);
            }
        }

        return CreateBurnedTintMaterial(source);
    }

    private Material CreateBurnedMaterial(Material source, Texture burnedTexture)
    {
        Material material = new(source)
        {
            name = $"{source.name} Wildfire Burned",
            mainTexture = burnedTexture,
            hideFlags = HideFlags.HideAndDontSave,
        };
        _originalsById[material.GetEntityId()] = source;
        _originalsByName[material.name] = source;
        return material;
    }

    private Material CreateBurnedTintMaterial(Material source)
    {
        Material material = new(source)
        {
            name = $"{source.name} Wildfire Burned",
            hideFlags = HideFlags.HideAndDontSave,
        };
        SetColorIfPresent(material, "_BaseColor", new Color(0.18f, 0.16f, 0.14f, 1f));
        SetColorIfPresent(material, "_Color", new Color(0.18f, 0.16f, 0.14f, 1f));
        _originalsById[material.GetEntityId()] = source;
        _originalsByName[material.name] = source;
        return material;
    }

    internal int RestoreBurnedTextures(BlockObject blockObject)
    {
        return blockObject.Transform
            .GetComponentsInChildren<Renderer>(includeInactive: true)
            .Where(IsStructureVisualRenderer)
            .Sum(RestoreBurnedTextures);
    }

    private int RestoreBurnedTextures(Renderer renderer)
    {
        Material?[] materials = renderer.sharedMaterials;
        Material?[] restoredMaterials = materials
            .Select(RestoreBurnedMaterialOrOriginal)
            .ToArray();
        int restoredMaterialCount = Enumerable.Range(0, materials.Length)
            .Count(index => !ReferenceEquals(materials[index], restoredMaterials[index]));

        if (restoredMaterialCount > 0)
        {
            renderer.sharedMaterials = restoredMaterials;
        }

        return restoredMaterialCount;
    }

    private Material? RestoreBurnedMaterialOrOriginal(Material? material)
    {
        if (material is null || !IsBurnedMaterial(material))
        {
            return material;
        }

        if (_originalsById.TryGetValue(material.GetEntityId(), out Material? original))
        {
            return original;
        }

        return _originalsByName.TryGetValue(material.name, out Material? originalByName)
            ? originalByName
            : material;
    }

    private static void SetColorIfPresent(Material material, string propertyName, Color color)
    {
        if (material.HasProperty(propertyName))
        {
            material.SetColor(propertyName, color);
        }
    }

    private static bool IsBurnedMaterial(Material material)
    {
        return material.name.EndsWith(" Wildfire Burned", StringComparison.Ordinal);
    }

    private static bool IsStructureVisualRenderer(Renderer renderer)
    {
        if (renderer is SpriteRenderer or LineRenderer or TrailRenderer or ParticleSystemRenderer)
        {
            return false;
        }

        string path = TransformPath(renderer.transform);
        string[] skippedPathTokens =
        {
            "Status",
            "Icon",
            "Notification",
            "Marker",
            "Highlight",
            "Selection",
            "Preview",
            "Guideline",
            "Floating",
        };
        return !skippedPathTokens.Any(token => path.Contains(token, StringComparison.OrdinalIgnoreCase));
    }

    private static string TransformPath(Transform transform)
    {
        return transform.parent is null
            ? transform.name
            : $"{TransformPath(transform.parent)}/{transform.name}";
    }
}
