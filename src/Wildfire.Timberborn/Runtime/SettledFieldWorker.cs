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
    // Plant and closure readers both use the registry's managed dictionary.
    // Require the same reviewed assemblies before sharing a settled read.
    internal static bool CanReadEntities(int count) =>
        count >= 4096 && Environment.ProcessorCount > 1 && ReviewedEntities.Value;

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

    internal static T ReadAlongside<T>(Func<T> readFields, Action checkBodies, out long duration)
    {
        var task = Task.Run(() =>
        {
            long start = Stopwatch.GetTimestamp();
            var fields = readFields();
            return (fields, elapsed: Stopwatch.GetTimestamp() - start);
        });
        try { checkBodies(); }
        catch (Exception bodies)
        {
            PlanningWorker.DrainOnFailure(task, bodies);
            throw;
        }
        var result = task.GetAwaiter().GetResult();
        duration = result.elapsed;
        return result.fields;
    }
}
