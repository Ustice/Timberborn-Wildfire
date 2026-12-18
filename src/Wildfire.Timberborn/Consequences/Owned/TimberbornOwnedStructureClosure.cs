using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Consequences;

public readonly record struct TimberbornOwnedStructureClosure(Guid EntityId, bool Damaged, bool Dangerous)
{
    public bool Closed => Damaged || Dangerous;
}

public readonly record struct TimberbornOwnedStructureClosureResult(int Closed, int Open, int Unavailable);

/// <summary>Exact retained native owners only. Closure cannot repair damage or refill material.</summary>
public interface ITimberbornOwnedStructureClosureApi
{
    TimberbornOwnedStructureClosureResult Synchronize(IReadOnlyList<TimberbornOwnedStructureClosure> structures);
}

public sealed partial class TimberbornOwnedDeltaConsumer
{
    internal void CaptureClosures(HashSet<uint> dangerous, List<TimberbornOwnedStructureClosure> closures)
    {
        if (_consuming) throw new InvalidOperationException("Cannot capture closures during delivery.");
        _consuming = true;
        try
        {
            bool settled = _guard is NativeResourceCoordinator { DispatchCapture: not null };
            _origins.CaptureClosures(_damage, _bodies, _nativeDefinitions is not null, dangerous, closures, settled);
        }
        finally { _consuming = false; }
    }
}
