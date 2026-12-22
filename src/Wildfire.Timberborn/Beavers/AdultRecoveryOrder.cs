using Timberborn.BehaviorSystem;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Beavers;

// Urgent native needs come first. Return water, then unused fertilizer,
// then look for ordinary work. Either return can be installed first.
internal static class AdultRecoveryOrder
{
    internal static Position<FertilizerRecoveryRoot> Fertilizer(BehaviorManager manager)
    {
        var (roots, worker) = TimberbornAdultRecoveryRoots.Read(manager);
        return new(roots, worker, "Fertilizer recovery was duplicated or reordered.");
    }

    internal static Position<BorrowedDutyBehavior> Water(BehaviorManager manager)
    {
        var (roots, worker) = TimberbornAdultRecoveryRoots.Read(manager);
        int before = worker;
        for (int i = 0; i < roots.Count; i++)
        {
            if (roots[i] is not FertilizerRecoveryRoot) continue;
            if (i != worker - 1) throw new InvalidOperationException("Native fertilizer recovery adjacency changed.");
            before = i;
        }
        return new(roots, before, "Borrowed return was duplicated or reordered.");
    }

    // Re-read the native order for every operation, including the actual
    // installation after a successful preflight. Never move another root.
    internal readonly ref struct Position<T> where T : RootBehavior
    {
        private readonly List<RootBehavior> _roots;
        private readonly int _before;
        private readonly string _conflict;

        internal Position(List<RootBehavior> roots, int before, string conflict) =>
            (_roots, _before, _conflict) = (roots, before, conflict);

        internal bool IsInstalled(T recovery) => Inspect(recovery) == Placement.Installed;

        internal void RequireInstallable(T recovery) => NeedsInsertion(recovery);

        internal void Install(T recovery)
        {
            if (NeedsInsertion(recovery)) _roots.Insert(_before, recovery);
        }

        private bool NeedsInsertion(T recovery) => Inspect(recovery) switch
        {
            Placement.Missing => true,
            Placement.Installed => false,
            _ => throw new InvalidOperationException(_conflict)
        };

        private enum Placement { Missing, Installed, Conflict }

        private Placement Inspect(T recovery)
        {
            var result = Placement.Missing;
            for (int i = 0; i < _roots.Count; i++)
            {
                if (_roots[i] is not T) continue;
                // Only one index is valid, so any duplicate also fails here.
                if (i != _before - 1 || !ReferenceEquals(_roots[i], recovery)) return Placement.Conflict;
                result = Placement.Installed;
            }
            return result;
        }
    }
}
