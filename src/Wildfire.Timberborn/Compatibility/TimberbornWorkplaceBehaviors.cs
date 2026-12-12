using System.Reflection;
using Timberborn.WorkSystem;
using Wildfire.Timberborn.FireBell;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Compatibility;

// WorkerRootBehavior accepts the first non-releasing offer. Both ash jobs
// must yield priority while the workplace is lending a worker to the bell.
internal static class TimberbornWorkplaceBehaviors
{
    private static readonly Lazy<FieldInfo> Behaviors = new(Verify);

    internal static List<WorkplaceBehavior> Mutable(Workplace workplace) =>
        Behaviors.Value.GetValue(workplace) as List<WorkplaceBehavior> ??
            throw new InvalidOperationException("Native workplace behavior storage changed.");

    internal static void PrioritizeRoutine(Workplace workplace, WorkplaceBehavior owner)
    {
        var current = workplace.WorkplaceBehaviors;
        if (current.Count == 0 || ReferenceEquals(current[0], owner)) return;
        if (workplace.GetComponent<BorrowedDutyWorkplaceBehavior>()?.IsArmed == true) return;
        var list = Mutable(workplace);
        int index = list.IndexOf(owner);
        if (index < 0) throw new InvalidOperationException("Ash behavior is absent from its workplace.");
        list.RemoveAt(index);
        list.Insert(0, owner);
    }

    private static FieldInfo Verify()
    {
        var directory = Path.GetDirectoryName(typeof(Workplace).Assembly.Location)!;
        if (Identify(directory, WorkSystem) == NativeBuild.Unknown)
            throw new InvalidOperationException("Native workplace ordering is not reviewed for this build.");
        var field = typeof(Workplace).GetField("_workplaceBehaviors", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field?.FieldType != typeof(List<WorkplaceBehavior>)) throw new InvalidOperationException("Native workplace behavior signature changed.");
        return field;
    }
}
