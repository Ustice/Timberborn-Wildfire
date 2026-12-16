using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// The native game already instantiates materials for individual growth stages.
// Change the texture on each slot without cloning the material again.
internal sealed class BurnedPlantMaterials
{
    internal enum Finish { Tree, Crop, Tint }
    private const string Suffix = " Wildfire Burned";
    private static readonly Color Char = new(.12f, .10f, .08f, 1f);
    private readonly TimberbornRuntimeBurnedTextureDeriver _textures;
    private readonly ITimberbornFireLogSink _log;
    private readonly List<Material> _materials = new();
    private readonly Queue<Slot> _marks = new();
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
            if (_materials[i] && Painted(renderer, i)) return true;
        return false;
    }

    private bool Painted(Renderer renderer, int index)
    {
        if (_materials[index].name.EndsWith(Suffix, StringComparison.Ordinal)) return true;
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
            try
            {
                var source = _materials[i];
                if (!source || Painted(renderer, i) || !PaintSlot(renderer, i, label, finish, global)) continue;
                copied |= _materials[i] != source;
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

    private bool PaintSlot(Renderer renderer, int index, string label, Finish finish, bool global)
    {
        var source = _materials[index];
        if (finish == Finish.Tint)
        {
            string color = source.HasProperty("_Color") ? "_Color" : "_BaseColor";
            if (!source.HasProperty(color)) return false;
            Clone(renderer, index).SetColor(color, Char);
            return true;
        }

        var (property, input) = Albedo(source, finish);
        if (input == null || _textures.DeriveBurnedTexture(input, label) is not { } burned) return false;
        // A new per-slot block would hide existing renderer-wide properties.
        renderer.GetPropertyBlock(Block, index);
        if (global || !Block.isEmpty || property == null)
        {
            var copy = Clone(renderer, index);
            if (property == null) copy.mainTexture = burned;
            else copy.SetTexture(property, burned);
            return true;
        }
        Block.SetTexture(property, burned);
        renderer.SetPropertyBlock(Block, index);
        Remember(new(renderer, index, property, burned, null, null));
        return true;
    }

    private static (string? Name, Texture? Input) Albedo(Material source, Finish finish)
    {
        var main = source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null;
        if (finish == Finish.Crop)
        {
            // Let Unity resolve custom [MainTexture] bindings on mixed shaders.
            if (!source.HasProperty("_MainTex")) return default;
            var crop = source.mainTexture;
            return (crop == main && !source.HasProperty("_BaseMap") ? "_MainTex" : null, crop);
        }
        if (main || !source.HasProperty("_BaseMap")) return ("_MainTex", main);
        return ("_BaseMap", source.GetTexture("_BaseMap"));
    }

    private Material Clone(Renderer renderer, int index)
    {
        var source = _materials[index];
        var copy = new Material(source) { name = source.name + Suffix, hideFlags = HideFlags.HideAndDontSave };
        Remember(new(renderer, index, null, null, source, copy));
        return _materials[index] = copy;
    }

    private readonly record struct Slot(Renderer Renderer, int Index, string? Property, Texture? Burned,
        Material? Original, Material? Copy);

    private void Remember(Slot slot)
    {
        // Retire old models faster than new ones arrive, without a full scan
        // when a forest burns or a farm is replanted.
        int checks = Math.Min(2, _marks.Count);
        for (int i = 0; i < checks; i++)
        {
            var prior = _marks.Dequeue();
            if (prior.Renderer) _marks.Enqueue(prior);
            else if (prior.Copy != null) TimberbornRuntimeBurnedTextureDeriver.Release(prior.Copy);
        }
        _marks.Enqueue(slot);
    }

    private void Restore(Slot slot)
    {
        var renderer = slot.Renderer;
        if (!renderer) return;
        renderer.GetSharedMaterials(_materials);
        if (slot.Index >= _materials.Count) return;
        if (slot.Property != null)
        {
            renderer.GetPropertyBlock(Block, slot.Index);
            if (Block.GetTexture(slot.Property) == slot.Burned) renderer.SetPropertyBlock(null, slot.Index);
            return;
        }
        if (_materials[slot.Index] != slot.Copy || slot.Original == null) return;
        _materials[slot.Index] = slot.Original;
        renderer.sharedMaterials = _materials.ToArray();
    }

    internal void Clear()
    {
        while (_marks.TryDequeue(out var slot))
        {
            try { Restore(slot); }
            catch (Exception error) when (TimberbornRuntimeBurnedTextureBehavior.ShouldSkipInvalidRendererOrMaterial(error))
            {
                _log.Warning($"wildfire_plant_scorch_restore_skipped type={error.GetType().Name}");
            }
            finally
            {
                if (slot.Copy != null) TimberbornRuntimeBurnedTextureDeriver.Release(slot.Copy);
            }
        }
        _materials.Clear();
        _block?.Clear();
    }
}
