using Timberborn.EntitySystem;
using System.Diagnostics;
using Timberborn.SoilMoistureSystem;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Runtime;

// Both readers borrow the same settled tick. No task may escape the
// caller's guard, including when validation on the main thread fails.
internal static class SettledFieldWorker
{
    // Even small maps can have hundreds of live trees and harvest stacks.
    // Use the same cutoff for binding checks, early moisture planning and
    // native presence so all three can overlap on a settled dispatch.
    private const int MinimumEntities = 768;

    internal static bool CanReadEntities(int count) =>
        count >= MinimumEntities && Environment.ProcessorCount > 1 && ReviewedEntities.Value;

    private static readonly Lazy<bool> ReviewedEntities = new(() => Reviewed(typeof(EntityRegistry),
        Common, EntitySystem, BaseComponentSystem, Gathering, Cutting, Goods,
        GoodStackSystem, InventorySystem, Yielding, BlockSystem, PlacementValues));

    // Checked separately so a different building implementation leaves the
    // plant readers available. Site.Inventory and Building.Spec are fields
    // exposed by managed getters in this build.
    private static readonly Lazy<bool> ReviewedConstruction = new(() =>
        Reviewed(typeof(EntityRegistry), Buildings, ConstructionSites));
    internal static bool SupportsConstruction => ReviewedConstruction.Value;

    // The soil interfaces do not promise concurrent reads. Only the reviewed
    // services' indexed array getters qualify. Unrecognized builds stay serial.
    internal static bool SupportsInstalledBuild() => Reviewed(typeof(ISoilMoistureService),
        SoilMoistureSystem, SoilContaminationSystem, MapIndexSystem, WaterSystem, TickSystem);

    private static bool Reviewed(Type service, params Library[] libraries)
    {
        try
        {
            var directory = Path.GetDirectoryName(service.Assembly.Location);
            return !string.IsNullOrEmpty(directory) && Identify(directory!, libraries) == NativeBuild.Steam1129;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    // Both workers launch from the caller. Nest the joins so a failure
    // starting, running or joining the second half still drains the first.
    internal static (int Inspected, long WorkerTicks) ReadHalves(int count, Func<int, int, int> read, Action checkLive)
    {
        int split = count / 2;
        int right = 0;
        long rightTicks = 0;
        void ReadRight() => right = ReadAlongside(() => read(split, count), checkLive, out rightTicks);

        int left = ReadAlongside(() => read(0, split), ReadRight, out long leftTicks);
        return (left + right, Math.Max(leftTicks, rightTicks));
    }

    internal static T ReadAlongside<T>(Func<T> readFields, Action checkBodies)
    {
        var task = Task.Run(readFields);
        try { checkBodies(); }
        catch (Exception bodies)
        {
            PlanningWorker.DrainOnFailure(task, bodies);
            throw;
        }
        return task.GetAwaiter().GetResult();
    }

    // Time only the work on the borrowed thread. The join and its failure
    // handling are the same in a trace, a quiet recording and a player build.
    internal static T ReadAlongside<T>(Func<T> readFields, Action checkBodies, out long duration)
    {
#if WILDFIRE_STEP_MESSAGES
        var result = ReadAlongside(() =>
        {
            long start = Stopwatch.GetTimestamp();
            var fields = readFields();
            return (fields, elapsed: Stopwatch.GetTimestamp() - start);
        }, checkBodies);
        duration = result.elapsed;
        return result.fields;
#else
        duration = 0;
        return ReadAlongside(readFields, checkBodies);
#endif
    }
}
