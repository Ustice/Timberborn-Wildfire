using UnityEngine;
using Object = UnityEngine.Object;

namespace Wildfire.Timberborn.FireResponse.Presentation;

// Bend a private copy of the authored hose between its fixed tank connection
// and the deployed wand. Restoring the shared mesh also restores its original fit.
internal sealed class FlexibleHose : IDisposable
{
    private static readonly Vector3 Start = new(-.2f, .22f, 0);
    private static readonly Vector3 End = new(-.48f, .52f, .42f);
    private readonly MeshFilter _filter;
    private readonly Mesh _original, _mesh;
    private readonly Vector3[] _rest, _vertices;
    private readonly float[] _weights;

    internal FlexibleHose(Transform hose)
    {
        _filter = hose.GetComponentInChildren<MeshFilter>(true);
        _original = _filter.sharedMesh;
        _rest = _original.vertices;
        _vertices = new Vector3[_rest.Length];
        _weights = new float[_rest.Length];
        var axis = End - Start;
        for (int i = 0; i < _rest.Length; i++)
            _weights[i] = Mathf.SmoothStep(0, 1, Vector3.Dot(_rest[i] - Start, axis) / axis.sqrMagnitude);
        _mesh = Object.Instantiate(_original);
        _mesh.MarkDynamic();
        _filter.sharedMesh = _mesh;
    }

    internal void Connect(Vector3 inlet)
    {
        var delta = _filter.transform.InverseTransformPoint(inlet) - End;
        for (int i = 0; i < _rest.Length; i++)
            _vertices[i] = _rest[i] + _weights[i] * delta;
        _mesh.vertices = _vertices;
        _mesh.RecalculateNormals();
        _mesh.RecalculateBounds();
    }

    public void Dispose()
    {
        if (_filter && _filter.sharedMesh == _mesh) _filter.sharedMesh = _original;
        if (_mesh) Object.Destroy(_mesh);
    }
}
