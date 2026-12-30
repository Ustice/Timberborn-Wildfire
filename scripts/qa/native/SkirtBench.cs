using Timberborn.Timbermesh;
using UnityEngine;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed class SkirtBench : IMaterialRepository
{
    private readonly Dictionary<string, Material> materials = new();

    public Material GetMaterial(string name)
    {
        if (!materials.TryGetValue(name, out var material))
            materials[name] = material = new Material(Shader.Find("Hidden/InternalErrorShader"));
        return material;
    }

    internal static void Run(string sample)
    {
        var host = new GameObject("Warden fitting sample");
        var repo = new SkirtBench();
        try
        {
            using var file = File.OpenRead(sample);
            var importer = new TimbermeshImporter(new StaticMeshBuilder(repo), Array.Empty<IModelPostprocessor>());
            importer.Import(file, host.transform);
            var filter = host.GetComponentsInChildren<MeshFilter>(true).Single();
            var mesh = filter.sharedMesh;
            Require(mesh.subMeshCount == 4 && mesh.triangles.Length == 3092 * 3, "Wrong skirt geometry");
            Require(repo.materials.Keys.ToHashSet().SetEquals(new[] { "BaseMetal.IronTeeth", "Details.IronTeeth",
                "Plaster_Orange.IronTeeth", "BaseWood_DarkBrown.IronTeeth" }), "Unknown atlas");
            VerifyRig(filter);
            VerifyMount(sample, importer);
            UnityEngine.Object.DestroyImmediate(mesh);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            foreach (var mat in repo.materials.Values) UnityEngine.Object.DestroyImmediate(mat);
        }
    }

    private static void VerifyMount(string sample, TimbermeshImporter importer)
    {
        var actor = new GameObject("Pose");
        try
        {
            var pack = new GameObject("wildfire/characters/attachments/wardentank.ironteeth").transform;
            pack.SetParent(actor.transform, false);
            pack.localPosition = new Vector3(0, .35f, -.15f);
            pack.localRotation = Quaternion.Euler(55, 180, 0);
            pack.localScale = Vector3.one * .4f;
            var tank = new GameObject("Tank").AddComponent<MeshRenderer>();
            tank.transform.SetParent(pack, false);
            using (var fitting = new SkirtFitting(importer, actor.transform, sample))
            {
                fitting.Advance(0);
                var rest = fitting.Inspect("Applying", true);
                var skin = actor.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
                var top = .12f + skin.sharedMesh.vertices.Max(v => v.y) * .48f;
                Require(Math.Abs(rest.max.y - top) < .0001f, "Fitting report applied the pack scale twice");
                // Dip between two inspections. A camera-only measurement misses this.
                var origin = pack.localPosition;
                pack.localPosition = origin + Vector3.down * .25f;
                fitting.Advance(0);
                pack.localPosition = origin;
                fitting.Advance(0);
                Require(Math.Abs(fitting.LowestY - (rest.min.y - .25f)) < .0001f,
                    "Lost the brief hem dip between camera poses");
                var local = pack.InverseTransformPoint(skin.transform.position);
                pack.localRotation *= Quaternion.Euler(0, 0, 4);
                fitting.Advance(1f / 60);
                fitting.Inspect("Returning", true);
                Require(local == pack.InverseTransformPoint(skin.transform.position) && skin.transform.IsChildOf(pack), "Lost pack attachment");
                pack.gameObject.SetActive(false);
                fitting.Inspect("Idle", false);
                pack.gameObject.SetActive(true);
                tank.enabled = false;
                fitting.Advance(0);
                fitting.Inspect("Idle", false);
                tank.enabled = true;
                fitting.Advance(1f / 60);
                fitting.Inspect("Applying", true);
            }
            Require(tank && pack.childCount == 1, "Attachment cleanup damaged the tank");
        }
        finally { UnityEngine.Object.DestroyImmediate(actor); }
    }

    private static void VerifyRig(MeshFilter source)
    {
        var original = source.sharedMesh;
        var vertices = original.vertices;
        var rig = new SkirtRig(source);
        var skin = rig.Skin;
        Require(skin.sharedMesh != original && !source.GetComponent<MeshRenderer>().enabled, "Mutated shared gear");
        Require(skin.bones.Length == 14 && skin.sharedMaterials.Length == 4, "Wrong joints or material slots");
        var weights = skin.sharedMesh.boneWeights;
        var triangles = original.triangles;
        var totals = new int[14];
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int bone = weights[triangles[i]].boneIndex0;
            Require(weights[triangles[i + 1]].boneIndex0 == bone && weights[triangles[i + 2]].boneIndex0 == bone,
                "Triangle crosses a joint");
            totals[bone]++;
        }
        Require(totals[0] == 2052 && totals.Skip(1).All(n => n == 80), "Detached panels or studs");
        var baked = new Mesh();
        try
        {
            var moved = new HashSet<int>();
            float travel = 0;
            void Inspect(bool rest)
            {
                skin.BakeMesh(baked);
                var points = baked.vertices;
                for (int i = 0; i < points.Length; i++)
                {
                    float shift = Vector3.Distance(points[i], vertices[i]);
                    int bone = weights[i].boneIndex0;
                    if ((rest || bone == 0) && shift > .0001f) throw new InvalidDataException($"Unexpected shift {shift}");
                    if (shift > .001f) moved.Add(bone);
                    if (!skin.localBounds.Contains(points[i])) throw new InvalidDataException("Panel left rig bounds");
                    travel = Math.Max(travel, shift);
                }
            }

            Inspect(true);
            var root = source.transform.root;
            for (int i = 1; i <= 96; i++)
            {
                float phase = i / 24f * Mathf.PI * 2 * 1.25f;
                root.localPosition = new Vector3(.016f * Mathf.Sin(phase), .009f * Mathf.Cos(phase * 2), .005f * Mathf.Sin(2 * phase));
                rig.Advance(1f / 24);
                Inspect(false);
            }
            Require(moved.Count == 13 && travel < .03f && rig.PeakAngle is > .1f and <= 4.585f,
                "Missing or unbounded sway");
            var pose = baked.vertices;
            rig.Advance(0);
            skin.BakeMesh(baked);
            Require(baked.vertices.SequenceEqual(pose), "Paused coat moved");
            for (int i = 0; i < 180; i++) rig.Advance(1f / 60);
            Inspect(true);
            root.localPosition = Vector3.one;
            rig.Advance(1f / 60);
            Inspect(true);
            Require(original.uv2.Distinct().Count() == 14, "Shared hinge data was lost");
            Debug.Log($"BENCH skirt 3092 triangles, 4 material slots, 13 panels on one skin, 96 poses, peak local travel={travel:F5}");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(baked);
            UnityEngine.Object.DestroyImmediate(skin.sharedMesh);
        }
    }
}
