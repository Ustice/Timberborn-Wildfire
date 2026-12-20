using Timberborn.AssetSystem;
using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.TimeSystem;
using UnityEngine;
using UnityEngine.Rendering;
using Wildfire.Core;

namespace Wildfire.Timberborn.Mist;

// A single reusable mesh for all six roses. Only the settled cloud is
// visible. Rendering cannot spend water, claim smoke or extend the spray.
public sealed class MistPresentation : BaseComponent, IPostInitializableEntity, ILateUpdatableComponent, IDeletableEntity
{
    private readonly SpeedManager _speed;
    private readonly IAssetLoader _assets;
    private MistTower? _tower;
    private Spray? _spray;
    private bool _active;
    private float _phase;

    public MistPresentation(SpeedManager speed, IAssetLoader assets)
    {
        _speed = speed;
        _assets = assets;
    }

    public void PostInitializeEntity() => _tower = GetComponent<MistTower>();

    public void LateUpdate()
    {
        if (_tower is null) return;
        try
        {
            if (!_tower.Finished || !_tower.Cloud.Active)
            {
                if (_active) _spray?.Hide();
                _active = false;
                return;
            }
            if (!_active)
            {
                if (!_tower.TryLine(out var first, out var across)) return;
                _spray ??= new Spray(Transform.Find("#Finished"), _assets.Load<Material>("Materials/Goods/Water"));
                _spray.Show(first, across);
                _phase = 0;
                _active = true;
            }
            else if (_speed.CurrentSpeed == 0) return;
            _phase = Mathf.Repeat(_phase + Time.deltaTime * Mathf.Min(_speed.CurrentSpeed, 2) * 1.4f, 1);
            _spray!.Draw(_phase, _tower.Cloud);
        }
        catch (Exception error)
        {
            DeleteEntity();
            Debug.LogWarning($"wildfire_mist_animation_unavailable error={error}");
        }
    }

    public void DeleteEntity()
    {
        _tower = null;
        _spray?.Dispose();
        _spray = null;
    }

    private sealed class Spray : IDisposable
    {
        private const int Count = 36;
        private const int Drops = Count * MistCurtain.Width;
        private readonly GameObject _root;
        private readonly Mesh _mesh = new() { name = "Wildfire mist" };
        private readonly Vector3[] _positions = new Vector3[Drops * 6];
        private static readonly int[] Faces = { 0,2,3, 0,3,4, 0,4,5, 0,5,2, 1,3,2, 1,4,3, 1,5,4, 1,2,5 };

        public Spray(Transform parent, Material water)
        {
            _root = new GameObject("Wildfire.Mist") { layer = parent.gameObject.layer };
            try
            {
                _root.transform.SetParent(parent, true);
                _mesh.MarkDynamic();
                _mesh.vertices = _positions;
                _mesh.uv = new Vector2[_positions.Length];
                _mesh.colors = Enumerable.Repeat(Color.white, _positions.Length).ToArray();
                var indices = new int[Drops * Faces.Length];
                for (int i = 0; i < indices.Length; ++i) indices[i] = (i / Faces.Length) * 6 + Faces[i % Faces.Length];
                _mesh.triangles = indices;
                _mesh.bounds = new Bounds(new Vector3(0, 1.2f, 0), new Vector3(6.6f, 3, 2));
                _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var renderer = _root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = water;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                var sky = new MaterialPropertyBlock();
                sky.SetColor("_Color", new Color(.54f, .84f, .98f, .8f));
                sky.SetColor("_EmissionColor", new Color(.06f, .2f, .28f, 1));
                renderer.SetPropertyBlock(sky);
            }
            catch { Dispose(); throw; }
        }

        public void Show(Vector3Int first, Vector3Int across)
        {
            var center = new Vector3(first.x + .5f, first.z, first.y + .5f) +
                new Vector3(across.x, 0, across.y) * 2.5f;
            _root.transform.SetPositionAndRotation(center, Quaternion.LookRotation(new Vector3(across.y, 0, -across.x)));
            _root.SetActive(true);
        }

        public void Hide() => _root.SetActive(false);

        public void Draw(float phase, MistCurtain mist)
        {
            for (int n = 0; n < Drops; ++n)
            {
                int slot = n / Count;
                int at = n * 6;
                if (!mist.HasDroplets(slot))
                {
                    Array.Clear(_positions, at, 6);
                    continue;
                }
                float t = Mathf.Repeat(phase + (n % Count) / (float)Count + slot * .157f, 1);
                float spread = Mathf.Sin(n * 2.4f);
                float side = 2.5f - slot;
                // Short coherent stream at the mouth, separating into fine
                // drops which slow laterally and fall onto their own tile.
                float travel = t * (2 - t);
                var point = new Vector3(Mathf.Lerp(side * .315f, side + .47f * spread, travel),
                    2.084f + .23f * t - 2.26f * t * t,
                    -.531f + (.53f + .4f * Mathf.Cos(n * 2.4f)) * travel);
                float r = .022f + .009f * spread;
                var axis = new Vector3(side * 1.35f * (1 - t), .23f - 4.52f * t, 1 - t).normalized;
                var along = axis * (r * (3 - 1.8f * t));
                var edge = Vector3.Cross(Vector3.forward, axis).normalized * r;
                var normal = Vector3.Cross(axis, edge);
                _positions[at] = point + along;
                _positions[at+1] = point - along;
                _positions[at+2] = point + edge;
                _positions[at+3] = point + normal;
                _positions[at+4] = point - edge;
                _positions[at+5] = point - normal;
            }
            _mesh.vertices = _positions;
            _mesh.RecalculateNormals();
        }

        public void Dispose()
        {
            if (_root) { Hide(); UnityEngine.Object.Destroy(_root); }
            if (_mesh) UnityEngine.Object.Destroy(_mesh);
        }
    }
}
