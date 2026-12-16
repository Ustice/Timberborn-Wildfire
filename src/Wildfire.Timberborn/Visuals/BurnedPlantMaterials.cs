using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// The native game already instantiates one material per growth stage and
// renderer. Override the texture on that slot without cloning the material.
internal sealed class BurnedPlantMaterials
{
    internal enum Finish { Tree, Crop, Tint }
    private const string Suffix = " Wildfire Burned";
    private static readonly Color Char = new(.12f, .10f, .08f, 1f);
    private readonly TimberbornRuntimeBurnedTextureDeriver _textures;
    private readonly ITimberbornFireLogSink _log;
    private readonly List<Material> _materials = new();
    private MaterialPropertyBlock? _block;
    private MaterialPropertyBlock Block => _block ??= new MaterialPropertyBlock();

    internal BurnedPlantMaterials(TimberbornRuntimeBurnedTextureDeriver textures, ITimberbornFireLogSink log)
    {
        _textures = textures;
        _log = log;
    }

    internal bool IsBurned(Renderer renderer)
    {
        if (!renderer) return false;
        renderer.GetSharedMaterials(_materials);
        for (int i = 0; i < _materials.Count; i++)
            if (_materials[i] && Painted(renderer, i, _materials[i])) return true;
        return false;
    }

    private bool Painted(Renderer renderer, int index, Material source)
    {
        if (source.name.EndsWith(Suffix, StringComparison.Ordinal)) return true;
        if (!renderer.HasPropertyBlock()) return false;
        renderer.GetPropertyBlock(Block, index);
        return _textures.IsOutput(Block.GetTexture("_MainTex")) || _textures.IsOutput(Block.GetTexture("_BaseMap"));
    }

    internal int Paint(Renderer renderer, string label, Finish finish)
    {
        renderer.GetSharedMaterials(_materials);
        renderer.GetPropertyBlock(Block);
        bool global = !Block.isEmpty;
        int changed = 0;
        bool copied = false;
        for (int i = 0; i < _materials.Count; i++)
        {
            var source = _materials[i];
            if (!source || Painted(renderer, i, source)) continue;
            try
            {
                if (finish == Finish.Tint)
                {
                    string color = source.HasProperty("_Color") ? "_Color" : "_BaseColor";
                    if (!source.HasProperty(color)) continue;
                    Clone(renderer, i, source).SetColor(color, Char);
                    copied = true;
                }
                else
                {
                    var (property, input) = Albedo(source, finish);
                    if (input == null || _textures.DeriveBurnedTexture(input, label) is not { } burned) continue;
                    renderer.GetPropertyBlock(Block, i);
                    if (!global && Block.isEmpty && property != null)
                    {
                        Block.SetTexture(property, burned);
                        renderer.SetPropertyBlock(Block, i);
                        Remember(new(renderer, i, property, burned, null, null));
                    }
                    else
                    {
                        // A per-slot block would hide a renderer-wide override.
                        var copy = Clone(renderer, i, source);
                        if (property == null) copy.mainTexture = burned;
                        else copy.SetTexture(property, burned);
                        copied = true;
                    }
                }
                changed++;
            }
            catch (Exception failure) when (TimberbornRuntimeBurnedTextureBehavior.ShouldSkipInvalidRendererOrMaterial(failure))
            {
                _log.Warning($"{TimberbornRuntimeBurnedTextureBehavior.TreeBurnedTextureMaterialSkippedToken} " +
                    $"reason=material_invalid target={TimberbornQaCommandBridge.FormatToken(label)} " +
                    $"message={TimberbornQaCommandBridge.FormatToken(failure.Message)}");
            }
        }
        if (copied) renderer.sharedMaterials = _materials.ToArray();
        return changed;
    }

    private static (string? Name, Texture? Input) Albedo(Material source, Finish finish)
    {
        var main = source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
        if (finish == Finish.Crop)
        {
            var crop = source.HasProperty("_MainTex") ? source.mainTexture : null;
            return (crop == main ? "_MainTex" : null, crop);
        }
        if (main || !source.HasProperty("_BaseMap")) return ("_MainTex", main);
        return ("_BaseMap", source.GetTexture("_BaseMap"));
    }

    private Material Clone(Renderer renderer, int index, Material source)
    {
        var copy = new Material(source) { name = source.name + Suffix, hideFlags = HideFlags.HideAndDontSave };
        Remember(new(renderer, index, null, null, source, copy));
        return _materials[index] = copy;
    }

    private readonly record struct Slot(Renderer Renderer, int Index, string? Property, Texture? Burned,
        Material? Original, Material? Copy);
    private readonly List<Slot> _marks = new();
    private int _cursor;

    private void Remember(Slot slot)
    {
        // Reclaim retired models gradually as plants are harvested and replaced.
        if (_cursor >= _marks.Count) _cursor = 0;
        if (_marks.Count > 0 && !_marks[_cursor].Renderer)
        {
            if (_marks[_cursor].Copy is { } copy && copy) TimberbornRuntimeBurnedTextureDeriver.Release(copy);
            _marks[_cursor] = slot;
        }
        else _marks.Add(slot);
        _cursor++;
    }

    internal void Clear()
    {
        foreach (var slot in _marks)
        {
            if (slot.Renderer)
            {
                slot.Renderer.GetSharedMaterials(_materials);
                if (slot.Index < _materials.Count)
                {
                    if (slot.Property != null)
                    {
                        slot.Renderer.GetPropertyBlock(Block, slot.Index);
                        if (Block.GetTexture(slot.Property) == slot.Burned)
                            slot.Renderer.SetPropertyBlock(null, slot.Index);
                    }
                    else if (_materials[slot.Index] == slot.Copy && slot.Original != null)
                    {
                        _materials[slot.Index] = slot.Original;
                        slot.Renderer.sharedMaterials = _materials.ToArray();
                    }
                }
            }
            if (slot.Copy != null) TimberbornRuntimeBurnedTextureDeriver.Release(slot.Copy);
        }
        _marks.Clear();
        _materials.Clear();
        _block?.Clear();
    }
}
