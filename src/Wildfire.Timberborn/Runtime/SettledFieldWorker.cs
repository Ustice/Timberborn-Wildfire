using Timberborn.EntitySystem;
using Timberborn.SoilMoistureSystem;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Runtime;

// Workers borrow the same settled tick. No task may escape the
// caller's guard, including when validation on the main thread fails.
internal static class SettledFieldWorker
{
    // Even small maps can have hundreds of live trees and harvest stacks.
    // Use the same cutoff for binding checks, early moisture planning and
    // native presence so all three can overlap on a settled dispatch.
    private const int MinimumEntities = 768;

    internal static bool CanReadEntities(int count) =>
        count >= MinimumEntities && Environment.ProcessorCount > 1 && ReviewedEntities.Value;

    // Crop.Yielder reads its cuttable reference and Cuttable.Yielder's
    // backing field. Both assemblies must match before workers follow it.
    private static readonly Lazy<bool> ReviewedEntities = new(() => Reviewed(typeof(EntityRegistry),
        Common, EntitySystem, BaseComponentSystem, Gathering, Cutting, Fields, Goods,
        GoodStackSystem, InventorySystem, Yielding, BlockSystem, PlacementValues));

    // Checked separately so a different building implementation leaves the
    // plant readers available. Site.Inventory and Building.Spec are fields
    // exposed by managed getters in this build.
    private static readonly Lazy<bool> ReviewedConstruction = new(() =>
        Reviewed(typeof(EntityRegistry), Buildings, ConstructionSites));
    internal static bool SupportsConstruction => ReviewedConstruction.Value;

    // The three store roles expose Inventory through backing fields. Other
    // versions and other roles keep their inventory lookup on the game thread.
    private static readonly Lazy<bool> ReviewedStores = new(() =>
        Reviewed(typeof(EntityRegistry), SimpleOutputBuildings, Stockpiles, Workshops));
    internal static bool SupportsStores => ReviewedStores.Value;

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

    // Reserve the third reader for large captures with headroom for
    // rendering, environment reads and the game thread.
    // Launch from the caller and unwind in reverse order on every failure.
    internal static int ReadBindings(int count, int processors, Func<int, int, int> read, Action checkLive)
    {
        int readers = count >= 4096 && processors >= 8 ? 3 : 2;
        return ReadFrom(0, readers);

        int ReadFrom(int start, int remaining)
        {
            if (remaining == 1) return ReadAlongside(() => read(start, count), checkLive);
            int end = start + (count - start) / remaining;
            int rest = 0;
            int first = ReadAlongside(() => read(start, end), () => rest = ReadFrom(end, remaining - 1));
            return first + rest;
        }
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
}
