using System;
using System.IO;
using System.Linq;
using Timberborn.Timbermesh;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Wildfire.Research;

// This fitting exists for one actor in the disposable Warden review. Inherit
// the actual pack's animation and visibility without adding a saved component.
internal sealed class SkirtFitting : IDisposable
{
    private readonly Transform model;
    private readonly MeshRenderer tank;
    private readonly GameObject garment;
    private readonly SkirtRig rig;
    private readonly Mesh imported;
    private readonly Mesh baked;

    internal SkirtFitting(TimbermeshImporter importer, Transform model, string sample)
    {
        this.model = model;
        tank = model.GetComponentsInChildren<MeshRenderer>().Single(r => r.enabled &&
            r.transform.parent.name.StartsWith("wildfire/characters/attachments/wardentank.", StringComparison.Ordinal));
        baked = new Mesh();
        garment = new GameObject("Warden tailoring trial");
        try
        {
            // The initial frame is the saved, stationary spray pose. Calibrate
            // once in character space, then let the animated pack move the belt.
            garment.transform.SetParent(tank.transform.parent, false);
            garment.transform.SetPositionAndRotation(model.TransformPoint(new Vector3(0, .12f, 0)), model.rotation);
            garment.transform.localScale = Vector3.one * (.48f / tank.transform.parent.lossyScale.x);
            using var file = File.OpenRead(sample);
            importer.Import(file, garment.transform);
            var source = garment.GetComponentsInChildren<MeshFilter>(true).Single();
            imported = source.sharedMesh;
            rig = new SkirtRig(source);
            Debug.Log($"SKIRT mounted position={garment.transform.localPosition:F5} rotation={garment.transform.localEulerAngles:F3} scale={garment.transform.localScale:F4}");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Advance(float seconds)
    {
        if (garment.activeSelf != tank.enabled) garment.SetActive(tank.enabled);
        if (garment.activeInHierarchy) rig.Advance(seconds);
    }

    internal Bounds Inspect(string phase, bool worn)
    {
        var skin = rig.Skin;
        if ((skin.enabled && skin.gameObject.activeInHierarchy) != worn)
            throw new InvalidDataException("Skirt visibility differs from Warden gear");
        if (!worn)
        {
            Debug.Log($"SKIRT {phase} hidden");
            return default;
        }
        // Account for the pack scale once. On the supported Unity build the
        // default bake has already scaled positions before our world transform.
        skin.BakeMesh(baked, true);
        var vertices = baked.vertices;
        var toModel = model.worldToLocalMatrix * skin.transform.localToWorldMatrix;
        var bounds = new Bounds(toModel.MultiplyPoint3x4(vertices[0]), Vector3.zero);
        foreach (var point in vertices) bounds.Encapsulate(toModel.MultiplyPoint3x4(point));
        Debug.Log($"SKIRT {phase} min={bounds.min:F4} max={bounds.max:F4} tank={model.InverseTransformPoint(tank.bounds.center):F4}");
        return bounds;
    }

    public void Dispose()
    {
        if (rig?.Skin)
        {
            Debug.Log($"SKIRT peakDegrees={rig.PeakAngle:F3}");
            Release(rig.Skin.sharedMesh);
        }
        Release(imported);
        Release(garment);
        Release(baked);

        static void Release(Object item)
        {
            if (!item) return;
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
