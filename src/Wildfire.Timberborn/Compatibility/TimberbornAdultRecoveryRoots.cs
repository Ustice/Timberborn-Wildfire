using System.Reflection;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;
using Timberborn.BehaviorSystem;

namespace Wildfire.Timberborn.Compatibility;

/// <summary>Installed native adult root layout only; callers own their insertion and adjacency policy.</summary>
internal static class TimberbornAdultRecoveryRoots
{
    private static readonly Lazy<FieldInfo> Roots = new(Verify);
    private const string WorkerRoot = "Timberborn.WorkSystem.WorkerRootBehavior";
    private static readonly string[] Anchors =
    {
        "Timberborn.CharacterControlSystem.CharacterControlRootBehavior", "Timberborn.MortalSystem.DeadRootBehavior",
        "Timberborn.Carrying.CarryRootBehavior", "Timberborn.DeathSystem.DieRootBehavior",
        "Timberborn.BeaverContaminationSystem.ContaminateRootBehavior", "Timberborn.NeedBehaviorSystem.CriticalNeederRootBehavior",
        "Timberborn.Wandering.StrandedRootBehavior", WorkerRoot,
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

    internal static (List<RootBehavior> Roots, int Worker) Read(BehaviorManager manager)
    {
        var roots = (List<RootBehavior>)Roots.Value.GetValue(manager)!;
        return (roots, WorkerIndex(roots));
    }

    private static int WorkerIndex(List<RootBehavior> roots)
    {
        // Ignore other mods' entries, but every native anchor must occur
        // exactly once in the reviewed sequence, including those after work.
        int next = 0, worker = -1;
        for (int i = 0; i < roots.Count; i++)
        {
            string? name = roots[i]?.GetType().FullName;
            int anchor = Array.IndexOf(Anchors, name);
            if (anchor < 0) continue;
            if (anchor != next) throw UnexpectedOrder();
            if (name == WorkerRoot) worker = i;
            next++;
        }
        if (next != Anchors.Length) throw UnexpectedOrder();
        return worker;
    }

    private static InvalidOperationException UnexpectedOrder() =>
        new("Native adult recovery requires unique ordered adult roots.");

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
