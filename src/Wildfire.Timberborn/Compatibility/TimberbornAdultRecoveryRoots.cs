using System.Reflection;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;
using Timberborn.BehaviorSystem;

namespace Wildfire.Timberborn.Compatibility;

/// <summary>Installed native adult root layout only; callers own their insertion and adjacency policy.</summary>
internal static class TimberbornAdultRecoveryRoots
{
    private static readonly Lazy<FieldInfo> Roots = new(Verify);
    private static readonly string[] Anchors =
    {
        "Timberborn.CharacterControlSystem.CharacterControlRootBehavior", "Timberborn.MortalSystem.DeadRootBehavior",
        "Timberborn.Carrying.CarryRootBehavior", "Timberborn.DeathSystem.DieRootBehavior",
        "Timberborn.BeaverContaminationSystem.ContaminateRootBehavior", "Timberborn.NeedBehaviorSystem.CriticalNeederRootBehavior",
        "Timberborn.Wandering.StrandedRootBehavior", "Timberborn.WorkSystem.WorkerRootBehavior",
        "Timberborn.NeedBehaviorSystem.NeederRootBehavior", "Timberborn.Wandering.WanderRootBehavior"
    };
    // Both kits and adults finish arbitration with the native wander root.
    // Leave foreign priority orders alone and never replace a native root.
    internal static bool TryInsertBeforeWander(BehaviorManager manager, RootBehavior guard, RootBehavior wander)
    {
        var roots = (List<RootBehavior>)Roots.Value.GetValue(manager)!;
        if (roots.Count == 0 || !ReferenceEquals(roots[roots.Count - 1], wander) ||
            roots.Any(root => ReferenceEquals(root, guard))) return false;
        roots.Insert(roots.Count - 1, guard);
        return true;
    }

    internal static List<RootBehavior> Read(BehaviorManager manager)
    {
        var roots = (List<RootBehavior>)Roots.Value.GetValue(manager)!;
        WorkerIndex(roots);
        return roots;
    }
    internal static int WorkerIndex(List<RootBehavior> roots)
    {
        int previous = -1, worker = -1;
        foreach (string anchor in Anchors)
        {
            int match = -1;
            for (int index = 0; index < roots.Count; index++)
            {
                if (roots[index]?.GetType().FullName != anchor) continue;
                if (match >= 0)
                    throw new InvalidOperationException("Native adult recovery requires unique ordered adult roots.");
                match = index;
            }
            if (match <= previous)
                throw new InvalidOperationException("Native adult recovery requires unique ordered adult roots.");
            previous = match;
            if (anchor == "Timberborn.WorkSystem.WorkerRootBehavior") worker = previous;
        }
        return worker;
    }

    private static FieldInfo Verify()
    {
        var directory = Path.GetDirectoryName(typeof(BehaviorManager).Assembly.Location)!;
        if (Identify(directory, BehaviorSystem, BeaverBehavior, WorkSystem) == NativeBuild.Unknown)
            throw new InvalidOperationException("Native adult recovery is not reviewed for this build.");
        var field = typeof(BehaviorManager).GetField("_rootBehaviors", BindingFlags.Instance | BindingFlags.NonPublic);
        return field?.FieldType == typeof(List<RootBehavior>) ? field :
            throw new InvalidOperationException("Native root behavior list shape changed.");
    }
}
