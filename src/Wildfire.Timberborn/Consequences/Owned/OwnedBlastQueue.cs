using UnityEngine;

namespace Wildfire.Timberborn.Consequences;

// A blast can synchronously kill a worker. Its district and job cleanup need
// their own inventory transfers, after delivery but before saves are admitted.
internal sealed class OwnedBlastQueue : ITimberbornNativeBlastRadiusApi
{
    private readonly ITimberbornNativeBlastRadiusApi _native;
    private readonly Queue<(Vector3Int Center, int Radius)> _pending = new();

    private readonly Action _requireDispatch;

    internal OwnedBlastQueue(ITimberbornNativeBlastRadiusApi native, Action requireDispatch)
    {
        _native = native;
        _requireDispatch = requireDispatch;
    }

    public TimberbornNativeBlastRadiusResult TriggerBlastRadius(Vector3Int center, int radius)
    {
        _pending.Enqueue((center, radius));
        return new(0); // No native tiles have been processed yet.
    }

    internal void Deliver()
    {
        if (_pending.Count == 0) return;
        _requireDispatch();
        while (_pending.Count > 0)
        {
            var blast = _pending.Dequeue();
            _native.TriggerBlastRadius(blast.Center, blast.Radius);
            _requireDispatch();
        }
    }
}
