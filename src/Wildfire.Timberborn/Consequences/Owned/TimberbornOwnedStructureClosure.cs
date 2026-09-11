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
