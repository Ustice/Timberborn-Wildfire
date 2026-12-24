using System.Reflection;
using Timberborn.WorkSystem;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Compatibility;

internal static class TimberbornWorkplaceList
{
    private static readonly Lazy<FieldInfo> Behaviors = new(Verify);

    internal static List<WorkplaceBehavior> Mutable(Workplace workplace) =>
        Behaviors.Value.GetValue(workplace) as List<WorkplaceBehavior> ??
            throw new InvalidOperationException("Native workplace behavior storage changed.");

    // Move only the registered component. Another mod can override Equals
    // on any job in the list, including the neighbors saved during an alarm.
    internal static int IndexOfInstance(this List<WorkplaceBehavior> jobs, WorkplaceBehavior job)
    {
        for (int i = 0; i < jobs.Count; i++)
            if (ReferenceEquals(jobs[i], job)) return i;
        return -1;
    }

    internal static bool RemoveInstance(this List<WorkplaceBehavior> jobs, WorkplaceBehavior job)
    {
        int index = jobs.IndexOfInstance(job);
        if (index < 0) return false;
        jobs.RemoveAt(index);
        return true;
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
