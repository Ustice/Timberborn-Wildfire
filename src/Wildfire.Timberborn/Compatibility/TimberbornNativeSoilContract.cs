using System.Collections.Immutable;
using System.Reflection;
using System.Security.Cryptography;
using Timberborn.SoilContaminationSystem;
using Timberborn.TickSystem;
using Timberborn.MapIndexSystem;
using Timberborn.TerrainSystem;

namespace Wildfire.Timberborn.Compatibility;

internal sealed class TimberbornNativeSoilContract
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly ITickableSingletonService _scheduler;
    private readonly FieldInfo _entries;
    internal readonly IParallelTickableSingleton Original;
    internal readonly TimberbornNativeSoilTasks Tasks;

    internal TimberbornNativeSoilContract(ISoilContaminationService soil, ITickableSingletonService scheduler,
        MapIndexService indices, IThreadSafeColumnTerrainMap columns)
    {
        RequireSupported();
        _scheduler = scheduler;
        var soilAssembly = typeof(ISoilContaminationService).Assembly;
        var serviceType = soilAssembly.GetType("Timberborn.SoilContaminationSystem.SoilContaminationService", true)!;
        var simulatorType = soilAssembly.GetType("Timberborn.SoilContaminationSystem.SoilContaminationSimulator", true)!;
        var schedulerType = typeof(ITickableSingletonService).Assembly.GetType("Timberborn.TickSystem.TickableSingletonService", true)!;
        if (soil.GetType() != serviceType || scheduler.GetType() != schedulerType)
            throw new NotSupportedException("Ash soil source requires the original native services.");
        var simulator = serviceType.GetField("_soilContaminationSimulator", Fields)!.GetValue(soil)!;
        if (simulator.GetType() != simulatorType) throw new NotSupportedException("Native soil simulator changed.");
        foreach (var owner in new[] { (object)soil, simulator })
            if (!ReferenceEquals(owner.GetType().GetField("_mapIndexService", Fields)!.GetValue(owner), indices) ||
                !ReferenceEquals(owner.GetType().GetField("_threadSafeColumnTerrainMap", Fields)!.GetValue(owner), columns))
                throw new NotSupportedException("Ash source and native soil authority must share the same current column map.");
        Original = (IParallelTickableSingleton)simulator;
        _entries = schedulerType.GetField("_parallelTickableSingletons", Fields)!;
        Tasks = new(simulator);
    }

    internal void Replace(IParallelTickableSingleton before, IParallelTickableSingleton after)
    {
        var entries = (ImmutableArray<IParallelTickableSingleton>)_entries.GetValue(_scheduler)!;
        if (entries.IsDefault || entries.Count(value => ReferenceEquals(value, before)) != 1 ||
            entries.Any(value => ReferenceEquals(value, after)))
            throw new NotSupportedException("Native soil scheduling must contain exactly one original entry.");
        _entries.SetValue(_scheduler, entries.SetItem(entries.IndexOf(before), after));
    }

    internal bool Contains(IParallelTickableSingleton value) =>
        ((ImmutableArray<IParallelTickableSingleton>)_entries.GetValue(_scheduler)!).Count(entry => ReferenceEquals(entry, value)) == 1;

    private static void RequireSupported()
    {
        var directory = Path.GetDirectoryName(typeof(ISoilContaminationService).Assembly.Location)!;
        foreach (var pair in Fingerprints)
        {
            var path = Path.Combine(directory, pair.Key + ".dll");
            if (!File.Exists(path)) throw new NotSupportedException("A required native ash soil assembly is unavailable.");
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            if (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() != pair.Value)
                throw new NotSupportedException("Native ash soil source requires its verified Timberborn assembly versions.");
        }
    }

    private static readonly IReadOnlyDictionary<string, string> Fingerprints = new Dictionary<string, string>
    {
        ["Timberborn.SoilContaminationSystem"] = "dca062222ef4b6334faddd79aa5cc94528e98cf9df1ed86c5781f08837bda97c",
        ["Timberborn.TickSystem"] = "5df66413408a54fc616343668600f114fd33056fafe0bf4b2465be084c55cb9d",
        ["Timberborn.TerrainSystem"] = "227f8f121a8032df3f05f38351a7f25a4cd359d87b0814bbf747c357e07b1b1e",
        ["Timberborn.MapIndexSystem"] = "98835422a1ece2779495dfd3751ec5346734bdf279393f63da4f76828483220e",
        ["Timberborn.Multithreading"] = "b6d19044c571b88139db1a2cba3acc7c4e0b3073b4c062de6fd3768e62a6f2c1",
    };
}
