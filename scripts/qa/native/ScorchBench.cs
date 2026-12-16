using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Timberborn.Timbermesh;
using UnityEngine;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Visuals;
using static Wildfire.Research.NativeBench;
using Object = UnityEngine.Object;

namespace Wildfire.Research;

// Use the shipped models and shader. The mod kit has no base-game textures,
// so give each native material name a stand-in with a common wood atlas.
internal sealed class ScorchBench : IMaterialRepository
{
    private readonly Dictionary<string, Material> _materials = new();
    private readonly Texture2D _atlas = new(512, 512);
    private readonly MaterialPropertyBlock _block = new();

    public Material GetMaterial(string name)
    {
        if (!_materials.TryGetValue(name, out var material))
            _materials[name] = material = new Material(Shader.Find("Unlit/Texture")) { name = name, mainTexture = _atlas };
        return material;
    }

    internal static void Run(string package)
    {
        var bench = new ScorchBench();
        var effects = AssetBundle.LoadFromFile(Path.Combine(package, "ComputeShaders/wildfire_effects_mac"));
        Require(effects, "Missing player effects");
        try
        {
            var shader = effects.LoadAllAssets<Shader>().Single(s => s.name == "Wildfire/Char");
            Require(shader.isSupported, "Char shader unsupported");
            bench._atlas.SetPixels(Enumerable.Repeat(new Color(.79f, .56f, .32f, 1f), 512 * 512).ToArray());
            bench._atlas.Apply(true, true);
            using var textures = new TimberbornRuntimeBurnedTextureDeriver();
            textures.UseShader(shader);
            foreach (string name in new[] { "FireBell.Folktails", "WardenStation.IronTeeth" })
                bench.Check(Path.Combine(package, "Buildings/FireResponse", name + ".timbermesh"), textures);
        }
        finally
        {
            foreach (var material in bench._materials.Values) Object.DestroyImmediate(material);
            Object.DestroyImmediate(bench._atlas);
            effects.Unload(true);
        }
    }

    private void Check(string file, TimberbornRuntimeBurnedTextureDeriver textures)
    {
        var host = new GameObject("Damage fixture");
        var finished = new GameObject("#Finished");
        finished.transform.SetParent(host.transform);
        var importer = new TimbermeshImporter(new StaticMeshBuilder(this), Array.Empty<IModelPostprocessor>());
        using (var stream = File.OpenRead(file)) importer.Import(stream, finished.transform);
        var meshes = finished.GetComponentsInChildren<MeshFilter>(true).Select(f => f.sharedMesh).Distinct().ToList();
        try
        {
            var cutaway = Object.Instantiate(finished, host.transform);
            cutaway.SetActive(false);
            var construction = Object.Instantiate(finished, host.transform);
            var entity = Empty<EntityComponent>();
            var model = Empty<BuildingModel>();
            Set(entity, "<EntityId>k__BackingField", Guid.NewGuid());
            Set(model, "<FinishedModel>k__BackingField", finished);
            Set(model, "<FinishedUncoveredModel>k__BackingField", cutaway);
            Bind(host, entity, model);
            int calls = 0;
            using var marks = new StructureScorch(source =>
            {
                calls++;
                return textures.DeriveBurnedTexture(source, "Structure");
            }, NullTimberbornFireLogSink.Instance);
            marks.Damaged(entity);
            marks.Clear(entity.EntityId);
            marks.Advance();
            Require(calls == 0, "Painted a cancelled owner");
            marks.Damaged(entity);
            marks.Damaged(entity);
            Require(calls == 0, "Baked textures inside the simulation");
            marks.Advance();
            marks.Advance();
            var baked = textures.DeriveBurnedTexture(_atlas, "Structure");
            Require(baked && baked != _atlas && !baked.isReadable, "Missing GPU atlas");
            int painted = Verify(finished, baked);
            int hidden = Verify(cutaway, baked);
            int total = Verify(construction, null);
            Require(painted > 0 && painted == hidden && total == 0 && calls == painted + hidden, "Wrong model scope");
            marks.Clear(entity.EntityId);
            Verify(finished, null);
            Verify(cutaway, null);
            CheckConflict(marks, entity, finished);
            Debug.Log($"BENCH scorch {Path.GetFileName(file)} slots={painted} + cutaway, cancellation, restoration and property block conflicts");
        }
        finally
        {
            Object.DestroyImmediate(host);
            foreach (var mesh in meshes) Object.DestroyImmediate(mesh);
        }
    }

    private int Verify(GameObject root, Texture2D expected)
    {
        int painted = 0;
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                var material = slots[i];
                Require(_materials[material.name] == material && material.mainTexture == _atlas, "Shared atlas changed");
                renderer.GetPropertyBlock(_block, i);
                if (expected && StructureScorch.IsWood(material.name))
                {
                    Require(_block.GetTexture("_MainTex") == expected, "Missing wood override");
                    painted++;
                }
                else Require(_block.isEmpty, "Changed trim or retained soot");
            }
        }
        return painted;
    }

    private void CheckConflict(StructureScorch marks, EntityComponent entity, GameObject finished)
    {
        var wood = finished.GetComponentsInChildren<MeshRenderer>(true)
            .First(r => r.sharedMaterials.Any(m => StructureScorch.IsWood(m.name)));
        int slot = Array.FindIndex(wood.sharedMaterials, m => StructureScorch.IsWood(m.name));
        _block.Clear();
        _block.SetFloat("_HeightCutoff", 17);
        wood.SetPropertyBlock(_block);
        marks.Damaged(entity);
        marks.Advance();
        wood.GetPropertyBlock(_block, slot);
        Require(_block.isEmpty, "Masked a mesh-wide property block");
        marks.Clear(entity.EntityId);
        wood.GetPropertyBlock(_block);
        Require(_block.GetFloat("_HeightCutoff") == 17, "Lost a native cutoff");
        wood.SetPropertyBlock(null);
        wood.SetPropertyBlock(_block, slot);
        marks.Damaged(entity);
        marks.Advance();
        wood.GetPropertyBlock(_block, slot);
        Require(_block.GetFloat("_HeightCutoff") == 17, "Overwrote a native property block");
        wood.SetPropertyBlock(null, slot);
        marks.Clear(entity.EntityId);
        marks.Damaged(entity);
        marks.Advance();
        _block.SetTexture("_MainTex", _atlas);
        wood.SetPropertyBlock(_block, slot);
        marks.Dispose();
        wood.GetPropertyBlock(_block, slot);
        Require(_block.GetTexture("_MainTex") == _atlas, "Erased a newer override during unload");
    }
}
