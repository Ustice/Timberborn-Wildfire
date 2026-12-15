using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Wildfire.Research;

// Fitting sample only. The native importer preserves two spare UV channels.
// One pivot per vertex lets the whole garment share a single renderer.
internal sealed class SkirtRig
{
    private readonly Transform root;
    private readonly List<Hinge> panels = new();
    private Vector3 lastPosition, velocity;
    internal SkinnedMeshRenderer Skin { get; }
    internal float PeakAngle { get; private set; }

    internal SkirtRig(MeshFilter source)
    {
        root = source.transform;
        var original = source.sharedMesh;
        var fabric = source.GetComponent<MeshRenderer>();
        var xz = original.uv2;
        var y = original.uv3;
        if (xz.Length != original.vertexCount || y.Length != original.vertexCount)
            throw new InvalidDataException("Missing Warden panel pivots");

        var indices = new Dictionary<Vector3, int> { [Vector3.zero] = 0 };
        var bones = new List<Transform> { root };
        var bind = new List<Matrix4x4> { Matrix4x4.identity };
        var weights = new BoneWeight[original.vertexCount];
        for (int i = 0; i < weights.Length; i++)
        {
            var pivot = new Vector3(xz[i].x, y[i].x, xz[i].y);
            if (!indices.TryGetValue(pivot, out int index))
            {
                index = bones.Count;
                indices.Add(pivot, index);
                var joint = new GameObject($"Hem {index}").transform;
                joint.SetParent(root, false);
                joint.localPosition = pivot;
                bones.Add(joint);
                bind.Add(Matrix4x4.Translate(-pivot));
                panels.Add(new Hinge(joint, pivot));
            }
            weights[i] = new BoneWeight { boneIndex0 = index, weight0 = 1 };
        }
        if (panels.Count != 13) throw new InvalidDataException($"Expected thirteen hem panels, got {panels.Count}");

        var mesh = UnityEngine.Object.Instantiate(original);
        mesh.bindposes = bind.ToArray();
        mesh.boneWeights = weights;
        // Keep auxiliary data off the material inputs. The source remains reusable.
        mesh.uv2 = mesh.uv3 = Array.Empty<Vector2>();
        var host = new GameObject("Warden coat");
        host.transform.SetParent(root, false);
        Skin = host.AddComponent<SkinnedMeshRenderer>();
        Skin.sharedMesh = mesh;
        Skin.sharedMaterials = fabric.sharedMaterials;
        Skin.rootBone = root;
        Skin.bones = bones.ToArray();
        var bounds = mesh.bounds;
        bounds.Expand(.10f);
        Skin.localBounds = bounds;
        fabric.enabled = false;
        lastPosition = root.position;
    }

    internal void Advance(float seconds)
    {
        if (seconds <= 0) return;
        var movement = root.position - lastPosition;
        lastPosition = root.position;
        // Avoid impulses from a teleport, a missed frame or a new assignment.
        if (seconds > .12f || movement.sqrMagnitude > .25f)
        {
            velocity = default;
            foreach (var panel in panels) panel.Reset();
            return;
        }

        var next = movement / seconds;
        var impulse = root.InverseTransformVector(velocity - next);
        velocity = next;
        foreach (var panel in panels)
        {
            panel.Advance(impulse, seconds);
            PeakAngle = Mathf.Max(PeakAngle, panel.Deflection);
        }
    }

    private sealed class Hinge
    {
        private readonly Transform joint;
        private readonly Vector3 radial, axis;
        private float angle, speed;
        internal float Deflection => Mathf.Abs(angle) * Mathf.Rad2Deg;

        internal Hinge(Transform joint, Vector3 pivot)
        {
            this.joint = joint;
            radial = new Vector3(pivot.x / .277f, 0, pivot.z / .221f).normalized;
            axis = Vector3.Cross(radial, Vector3.up);
        }

        internal void Reset()
        {
            speed = angle = 0;
            joint.localRotation = Quaternion.identity;
        }

        internal void Advance(Vector3 impulse, float seconds)
        {
            // A stiff leather hinge with a damped return. Split long frames to
            // keep the integration stable and limit travel next to the belt.
            speed += Mathf.Clamp(Vector3.Dot(impulse, radial) / .15f, -2, 2);
            int steps = Mathf.CeilToInt(seconds * 120);
            float dt = seconds / steps;
            for (int i = 0; i < steps; i++)
            {
                speed -= (127 * angle + 10 * speed) * dt;
                angle += speed * dt;
                if (Mathf.Abs(angle) <= .08f) continue;
                angle = Mathf.Clamp(angle, -.08f, .08f);
                speed = 0;
            }
            joint.localRotation = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis);
        }
    }
}
