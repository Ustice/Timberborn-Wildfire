using Timberborn.BlockSystem;
using Timberborn.BlockingSystem;
using Timberborn.Buildings;
using Timberborn.StatusSystem;
using Timberborn.TemplateSystem;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.FireSafety;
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
    private readonly Texture2D _atlas = new(1024, 1024);
    private readonly MaterialPropertyBlock _block = new();

    public Material GetMaterial(string name)
    {
        if (!_materials.TryGetValue(name, out var material))
        {
            _materials[name] = material = new Material(Shader.Find("Standard")) { name = name, mainTexture = _atlas };
            material.SetFloat("_Glossiness", .13f);
            material.color = name.Split('.')[0] switch
            {
                "BaseMetal" => new Color32(135, 167, 188, 255),
                "RoofPlanks" => new Color32(105, 185, 146, 255),
                "BaseWood_Yellow" => new Color32(255, 200, 75, 255),
                "BaseWood_LightBrown" => new Color32(255, 221, 165, 255),
                "BaseWood_DarkBrown" => new Color32(170, 136, 117, 255),
                "Plaster_Orange" => new Color32(250, 104, 38, 255),
                "BaseWood_Brown" => new Color32(199, 145, 96, 255),
                _ => new Color32(238, 221, 182, 255)
            };
        }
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
            bench._atlas.SetPixels(Enumerable.Repeat(new Color(.79f, .77f, .73f, 1f), 1024 * 1024).ToArray());
            bench._atlas.Apply(true, true);
            bench.CheckPlantMaterials(shader);
            using var textures = new TimberbornRuntimeBurnedTextureDeriver();
            Require(!textures.ScorchWood(bench._atlas), "CPU fallback ran without the shader");
            textures.UseShader(shader);
            var foliage = textures.DeriveBurnedTexture(bench._atlas, "Reference");
            Require(foliage && foliage.width == 1024, "Unexpected change to full-detail texture");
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

    private void CheckPlantMaterials(Shader shader)
    {
        var source = GetMaterial("Pine");
        var host = new GameObject("Plant surfaces");
        var renderer = host.AddComponent<MeshRenderer>();
        var neighbor = new GameObject("Neighbor");
        var second = neighbor.AddComponent<MeshRenderer>();
        second.sharedMaterial = source;
        renderer.sharedMaterials = new[] { source, source };
        var textures = new TimberbornRuntimeBurnedTextureDeriver();
        textures.UseShader(shader);
        try
        {
            var plants = textures.Plants;
            Require(plants.Paint(renderer, "Pine", BurnedPlantMaterials.Finish.Tree) == 2 &&
                    plants.Paint(renderer, "Pine", BurnedPlantMaterials.Finish.Tree) == 0 &&
                    plants.IsBurned(renderer) && !plants.IsBurned(second), "Repeated scorch or affected neighbor");
            renderer.GetPropertyBlock(_block, 0);
            var burned = _block.GetTexture("_MainTex");
            renderer.GetPropertyBlock(_block, 1);
            Require(burned && burned != _atlas && burned == _block.GetTexture("_MainTex") &&
                    renderer.sharedMaterials.All(m => m == source) && source.mainTexture == _atlas,
                "Tree slots changed material or missed the shared texture");

            _block.Clear();
            _block.SetColor("_Color", Color.green);
            second.SetPropertyBlock(_block);
            Require(plants.Paint(second, "Crop", BurnedPlantMaterials.Finish.Crop) == 1, "Crop was not charred");
            var copy = second.sharedMaterial;
            second.GetPropertyBlock(_block);
            Require(_block.GetColor("_Color") == Color.green && copy != source && copy.mainTexture == burned,
                "Lost the native renderer override or crop texture");
            _block.Clear();
            _block.SetColor("_Color", Color.red);
            renderer.SetPropertyBlock(_block, 1);
            textures.Dispose();
            renderer.GetPropertyBlock(_block, 0);
            Require(_block.isEmpty && !copy && !burned && second.sharedMaterial == source && source && _atlas,
                "Incorrect plant material disposal");
            renderer.GetPropertyBlock(_block, 1);
            Require(_block.GetColor("_Color") == Color.red, "Removed another system's later override");
            _block.Clear();
            using var fallback = new TimberbornRuntimeBurnedTextureDeriver();
            Require(fallback.Plants.Paint(second, "Stump", BurnedPlantMaterials.Finish.Tint) == 1 &&
                    second.sharedMaterial.color != source.color && second.sharedMaterial.mainTexture == _atlas,
                "Missing stump tint");
            Debug.Log("BENCH plant scorch multi-slot texture, neighbor, crop, tint, overrides and disposal");
        }
        finally
        {
            textures.Dispose();
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(neighbor);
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
            construction.SetActive(false);
            using var plate = new ScorchPlate(finished, Path.GetFileNameWithoutExtension(file));
            var before = plate.Capture("before");
            var entity = Empty<EntityComponent>();
            var model = Empty<BuildingModel>();
            Set(entity, "<EntityId>k__BackingField", Guid.NewGuid());
            Set(model, "<FinishedModel>k__BackingField", finished);
            Set(model, "<FinishedUncoveredModel>k__BackingField", cutaway);
            SetState(entity, "_entityState", "Initialized");
            var registry = new EntityRegistry();
            var blockable = new BlockableObject();
            var status = Empty<OwnedStructureFireStatus>();
            Set(status, "_danger", StatusToggle.CreatePriorityStatus("Hot", "Hot"));
            Set(status, "_damage", StatusToggle.CreatePriorityStatus("Damage", "Damage"));
            Bind(host, entity, model, Empty<Building>(), Empty<BlockObject>(), blockable, status,
                new TemplateSpec { TemplateName = Path.GetFileNameWithoutExtension(file) });
            registry.AddEntity(entity);
            int calls = 0;
            using var marks = new StructureScorch(source =>
            {
                calls++;
                return textures.ScorchWood(source);
            }, NullTimberbornFireLogSink.Instance);
            var closures = new TimberbornOwnedStructureClosureApi(registry) { Scorch = marks };
            var damage = new TimberbornOwnedStructureClosure(entity.EntityId, true, false);
            var other = new TimberbornOwnedStructureClosure(Guid.NewGuid(), false, false);
            foreach (var invalid in new[] { new[] { damage, damage }, new[] { damage, other, damage } })
            {
                bool rejected = false;
                try { closures.Synchronize(invalid); }
                catch (ArgumentException) { rejected = true; }
                Require(rejected && !status.Damaged, "Duplicate closure reached native damage");
            }
            void Update(bool damaged, bool dangerous)
            {
                var request = new TimberbornOwnedStructureClosure(entity.EntityId, damaged, dangerous);
                var result = closures.Synchronize(new[] { request });
                Require(result.Unavailable == 0 && status.Matches(damaged, dangerous) &&
                    blockable.IsUnblocked != request.Closed, "Damage, heat and closure diverged");
            }
            Update(false, true);
            marks.Advance();
            Verify(finished, null);
            Update(true, true);
            Update(false, false);
            marks.Advance();
            Require(calls == 0, "Painted a hot or cancelled owner");
            Update(true, true);
            Update(true, false);
            Update(true, false);
            Require(calls == 0, "Baked textures inside the simulation");
            marks.Advance();
            marks.Advance();
            var baked = textures.ScorchWood(_atlas);
            Require(baked && baked != _atlas && !baked.isReadable && baked.width == 512 && baked.height == 512,
                "Missing or oversized GPU atlas");
            var damaged = plate.Capture("damaged");
            int painted = Verify(finished, baked);
            int hidden = Verify(cutaway, baked);
            int total = Verify(construction, null);
            int expected = Path.GetFileName(file).StartsWith("FireBell", StringComparison.Ordinal) ? 4 : 2;
            Require(painted == expected && painted == hidden && total == 0 && calls == painted + hidden, "Wrong model scope");
            Update(false, false);
            Verify(finished, null);
            Verify(cutaway, null);
            plate.Verify(before, damaged);
            Update(true, false);
            marks.Advance();
            Verify(finished, baked);
            registry.RemoveEntity(entity);
            closures.Synchronize(Array.Empty<TimberbornOwnedStructureClosure>());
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
