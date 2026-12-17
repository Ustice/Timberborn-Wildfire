#if WILDFIRE_VERIFY_PROJECTION || WILDFIRE_AUDIT_FIELD_DELTAS
using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    // Diagnostic build only. Plan both paths from one guarded checkpoint. Neither
    // plan is dispatched before the comparison and native reread have succeeded.
    private void CheckAgainstFullRebuild(PreparedWorld actual, OwnedWorldCheckpoint checkpoint,
        TimberbornOwnedLifecycleObservation observation)
    {
        var membership = TimberbornOwnedMembershipPlan.Build(checkpoint.History, checkpoint.Consequences, observation);
        var expected = StageCurrentWorld(checkpoint with { History = membership.History, Consequences = membership.Consequences },
            observation.Current, observation.Current.CaptureFreshEligibleOwners(), requireExistingBindings: true);
        RequireUnchangedBindings(expected.Registry.CaptureBindings(), actual.Registry.CaptureBindings());
        if (!expected.DetachedHarvests.ToHashSet().SetEquals(actual.DetachedHarvests) ||
            !expected.FreshHarvests.ToHashSet().SetEquals(actual.FreshHarvests))
            throw new InvalidOperationException("Local update changed harvest eligibility.");
        CompareMaterial(expected.Registry, actual.Registry);
        var a = expected.Handoff;
        var b = actual.Handoff;
        if (a?.Token != b?.Token || (a is not null && b is not null &&
            (a.Requests.Count != b.Requests.Count || !a.Requests.Zip(b.Requests, SameRequest).All(equal => equal))))
            throw new InvalidOperationException("Local update changed the material handoff.");
    }

    private static void CompareMaterial(TimberbornNativeMaterialRegistry expected, TimberbornNativeMaterialRegistry actual)
    {
        for (int i = 0; i < expected.Grid.CellCount; i++)
            if (expected.GetBaselineDefinition(i) != actual.GetBaselineDefinition(i))
                throw new InvalidOperationException($"Local update changed the terrain at {i}.");
        if (expected.DesiredCells.Count != actual.DesiredCells.Count)
            throw new InvalidOperationException("Local update changed the number of occupied cells.");
        foreach (var pair in expected.DesiredCells)
        {
            var a = pair.Value;
            var b = actual.ResolveCell(pair.Key);
            if (a.Owner != b.Owner || a.PackedDefinition != b.PackedDefinition || a.Profile != b.Profile ||
                a.HasSameEntityStorageComposite != b.HasSameEntityStorageComposite ||
                a.Contributors.Count != b.Contributors.Count ||
                !a.Contributors.Zip(b.Contributors, (x, y) => x.Owner == y.Owner && x.Parts.SequenceEqual(y.Parts)).All(equal => equal))
                throw new InvalidOperationException($"Local update changed material contributors at {pair.Key}.");
        }
    }

    private static bool SameRequest(FireSimMaterialHandoffRequest a, FireSimMaterialHandoffRequest b) =>
        a.CellIndex == b.CellIndex && a.Mode == b.Mode && a.Expected == b.Expected && a.Incoming == b.Incoming &&
        a.SourceCellIndex == b.SourceCellIndex && a.PackedMaterial == b.PackedMaterial && a.CompanionMaterial == b.CompanionMaterial &&
        a.Archive?.CaptureToken == b.Archive?.CaptureToken && a.Archive?.SourceCellIndex == b.Archive?.SourceCellIndex &&
        a.Archive?.Identity == b.Archive?.Identity && a.Archive?.PackedCell == b.Archive?.PackedCell &&
        a.Archive?.Companion == b.Archive?.Companion;
}
#endif
