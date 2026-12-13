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
    internal IReadOnlyList<TimberbornOwnedStructureClosure> CaptureClosures(HashSet<uint> dangerous)
    {
        if (_consuming) throw new InvalidOperationException("Cannot capture closures during delivery.");
        _consuming = true;
        try { return _origins.CaptureClosures(_damage, _bodies, _nativeDefinitions is not null, dangerous); }
        finally { _consuming = false; }
    }
}
