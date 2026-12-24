using System.Linq.Expressions;
using System.Reflection;
using static Wildfire.Timberborn.Compatibility.NativeAssemblyProfile;
using Timberborn.SoilContaminationSystem;
using Timberborn.TickSystem;
using Timberborn.MapIndexSystem;
using Timberborn.TerrainSystem;
using TickSchedule = System.Collections.Immutable.ImmutableArray<Timberborn.TickSystem.IParallelTickableSingleton>;

namespace Wildfire.Timberborn.Compatibility;

internal sealed class TimberbornNativeSoilContract
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly ITickableSingletonService _scheduler;
    private readonly FieldInfo _entries;
    private readonly Func<TickSchedule> _readEntries;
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
        // Re-read the current schedule every tick without boxing its immutable array.
        _readEntries = Expression.Lambda<Func<TickSchedule>>(
            Expression.Field(Expression.Constant(scheduler), _entries)).Compile();
        Tasks = new(simulator);
    }

    internal void Replace(IParallelTickableSingleton before, IParallelTickableSingleton after)
    {
        var entries = _readEntries();
        int slot = UniqueSlot(entries, before);
        if (slot < 0 || entries.Any(value => ReferenceEquals(value, after)))
            throw new NotSupportedException("Native soil scheduling must contain exactly one original entry.");
        _entries.SetValue(_scheduler, entries.SetItem(slot, after));
    }

    internal bool ContainsExactlyOnce(IParallelTickableSingleton value) => UniqueSlot(_readEntries(), value) >= 0;

    // Use the exact slot we validated. IndexOf can call another mod's Equals.
    private static int UniqueSlot(TickSchedule entries, IParallelTickableSingleton target)
    {
        if (entries.IsDefault) return -1;
        int slot = -1;
        for (int i = 0; i < entries.Length; i++)
        {
            if (!ReferenceEquals(entries[i], target)) continue;
            if (slot >= 0) return -1;
            slot = i;
        }
        return slot;
    }

    private static void RequireSupported()
    {
        var directory = Path.GetDirectoryName(typeof(ISoilContaminationService).Assembly.Location)!;
        if (Identify(directory, SoilContaminationSystem, TickSystem, TerrainSystem, MapIndexSystem, Multithreading, WaterSystem) == NativeBuild.Unknown)
            throw new NotSupportedException("Native ash soil source requires its verified Timberborn assembly versions.");
    }
}
