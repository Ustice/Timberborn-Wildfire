using Timberborn.Buildings;
using Timberborn.EntitySystem;
using UnityEngine;

namespace Wildfire.Timberborn.Visuals;

// The closure owns the damage decision. The renderer owns only the temporary
// albedo override, which follows the native finished model through cutaways.
internal sealed class StructureScorch : IDisposable
{
    private readonly Dictionary<Guid, Marks> _damaged = new();
    private readonly Queue<Marks> _pending = new();
    private readonly MaterialPropertyBlock _block = new();
    private readonly List<Material> _materials = new();
    private readonly List<MeshRenderer> _renderers = new();
    private static readonly int Albedo = Shader.PropertyToID("_MainTex");

    private readonly Func<Texture, Texture2D?> _charWood;
    private readonly ITimberbornFireLogSink _log;

    internal StructureScorch(Func<Texture, Texture2D?> charWood, ITimberbornFireLogSink log)
    {
        _charWood = charWood;
        _log = log;
    }

    private sealed class Marks
    {
        internal Marks(EntityComponent entity) => Owner = entity;
        internal readonly EntityComponent Owner;
        internal readonly List<Slot> Slots = new();
    }

    private readonly record struct Slot(MeshRenderer Renderer, int Index, Texture2D Texture);

    internal void Damaged(EntityComponent entity)
    {
        if (_damaged.ContainsKey(entity.EntityId)) return;
        var marks = new Marks(entity);
        _damaged.Add(entity.EntityId, marks);
        _pending.Enqueue(marks);
    }

    // At most one building per frame, including on a restored map. A cancelled
    // ticket cannot paint a replacement that happens to occupy the same tile.
    internal void Advance()
    {
        if (!_pending.TryDequeue(out var marks)) return;
        var entity = marks.Owner;
        if (!entity || entity.Deleted || !_damaged.TryGetValue(entity.EntityId, out var current) ||
            !ReferenceEquals(current, marks)) return;
        try
        {
            if (!entity.TryGetComponent<BuildingModel>(out var model)) return;
            Paint(model.FinishedModel, marks);
            if (model.FinishedUncoveredModel != model.FinishedModel)
                Paint(model.FinishedUncoveredModel, marks);
        }
        catch (Exception error)
        {
            _log.Warning($"wildfire_structure_scorch_skipped type={error.GetType().Name}");
        }
        finally
        {
            _materials.Clear();
            _renderers.Clear();
            _block.Clear();
        }
    }

    private void Paint(GameObject? root, Marks marks)
    {
        if (!root) return;
        root.GetComponentsInChildren(true, _renderers);
        foreach (var renderer in _renderers)
        {
            // A per-slot block would mask values already set on the whole mesh.
            renderer.GetPropertyBlock(_block);
            if (!_block.isEmpty) continue;
            renderer.GetSharedMaterials(_materials);
            for (int i = 0; i < _materials.Count; i++)
            {
                var material = _materials[i];
                if (!material || !material.HasProperty(Albedo) ||
                    material.GetTexture(Albedo) is not Texture2D source ||
                    !(StructureAtlas.IsFaction(source) || IsWood(material.name))) continue;
                renderer.GetPropertyBlock(_block, i);
                if (!_block.isEmpty || _charWood(source) is not { } texture) continue;
                _block.SetTexture(Albedo, texture);
                renderer.SetPropertyBlock(_block, i);
                marks.Slots.Add(new Slot(renderer, i, texture));
            }
        }
    }

    // Use the two factions' timber and roof families. Leave highlights,
    // painted trim, windows, metal and stored goods in their original colors.
    internal static bool IsWood(string name) =>
        (name.StartsWith("BaseWood", StringComparison.Ordinal) ||
         name.StartsWith("IrregularPlanks", StringComparison.Ordinal) ||
         name.StartsWith("RoofPlanks", StringComparison.Ordinal) ||
         name.StartsWith("ThatchedRoof", StringComparison.Ordinal)) &&
        !name.StartsWith("IrregularPlanks_Metal", StringComparison.Ordinal) &&
        !name.StartsWith("BaseWood_Yellow", StringComparison.Ordinal) &&
        !name.StartsWith("BaseWood_Indigo", StringComparison.Ordinal) &&
        !name.StartsWith("IrregularPlanks_Yellow", StringComparison.Ordinal) &&
        !name.StartsWith("IrregularPlanks_Indigo", StringComparison.Ordinal);

    internal void Clear(Guid id)
    {
        if (!_damaged.Remove(id, out var marks)) return;
        Restore(marks);
    }

    private void Restore(Marks marks)
    {
        try
        {
            foreach (var slot in marks.Slots)
            {
                if (!slot.Renderer) continue;
                slot.Renderer.GetSharedMaterials(_materials);
                if (slot.Index >= _materials.Count) continue;
                slot.Renderer.GetPropertyBlock(_block, slot.Index);
                if (_block.GetTexture(Albedo) == slot.Texture)
                    slot.Renderer.SetPropertyBlock(null, slot.Index);
            }
        }
        catch (Exception error)
        {
            _log.Warning($"wildfire_structure_scorch_restore_skipped type={error.GetType().Name}");
        }
        finally
        {
            _materials.Clear();
            _block.Clear();
        }
    }

    public void Dispose()
    {
        foreach (var marks in _damaged.Values) Restore(marks);
        _damaged.Clear();
        _pending.Clear();
    }
}
