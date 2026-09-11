namespace Wildfire.Timberborn.Consequences;

public sealed record TimberbornOwnedStructureRebuildRequest(Guid EntityId, OwnedBodyAccountingProfile Profile);

/// <summary>Prepare reads only; the action creates a distinct, empty, fully payable native site.</summary>
public interface ITimberbornOwnedStructureRebuildApi
{
    Func<Guid> Prepare(TimberbornOwnedStructureRebuildRequest request);
}
