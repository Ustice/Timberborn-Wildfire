using System.Diagnostics;
using Timberborn.SoilMoistureSystem;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;

namespace Wildfire.Timberborn.Runtime;

// Both readers borrow the same settled tick. No task may escape the
// caller's guard, including when validation on the main thread fails.
internal static class SettledFieldWorker
{
    // The soil interfaces do not promise concurrent reads. Only the reviewed
    // services' indexed array getters qualify. Unrecognized builds stay serial.
    internal static bool SupportsInstalledBuild()
    {
        try
        {
            var directory = Path.GetDirectoryName(typeof(ISoilMoistureService).Assembly.Location);
            return !string.IsNullOrEmpty(directory) &&
                Identify(directory!, SoilMoistureSystem, SoilContaminationSystem, MapIndexSystem, WaterSystem, TickSystem)
                    == NativeBuild.Steam1129;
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
            try { task.GetAwaiter().GetResult(); }
            catch (Exception fields) { throw new AggregateException(bodies, fields); }
            throw;
        }
        var result = task.GetAwaiter().GetResult();
        duration = result.elapsed;
        return result.fields;
    }
}
