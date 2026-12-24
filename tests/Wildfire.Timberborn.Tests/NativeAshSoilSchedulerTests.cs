using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshSoilSchedulerTests
{
    [Fact]
    public void NativeSchedulerCallsOnlyReplacementOnceInTheOriginalPositionAndRestoresIt()
    {
        var f = new Fixture();
        var before = f.Marker("before"); var after = f.Marker("after"); var wrapper = f.Marker("soil");
        f.SetEntries(before, f.Simulator, after);
        var contract = f.Contract();
        f.Call(contract, "Replace", f.Simulator, wrapper);
        f.Call(f.Scheduler, "StartParallelTick");
        Assert.Equal(new[] { "before", "soil", "after" }, f.Events);
        Assert.False((bool)f.Get(f.Scheduler, "IsStartingParallelTick")!);
        Assert.False((bool)f.Get(f.Scheduler, "ParalleTicklIsFinished")!);
        var later = f.Marker("later");
        f.SetEntries(before, wrapper, after, later);
        f.Call(contract, "Replace", wrapper, f.Simulator);
        Assert.Equal(new[] { before, f.Simulator, after, later }, f.Entries);
    }

    [Fact]
    public void DuplicateOrMissingOriginalAndForeignMapFailBeforeSchedulerMutation()
    {
        var f = new Fixture(); var wrapper = f.Marker("soil");
        var contract = f.Contract();
        foreach (object[] entries in new object[][] { [f.Simulator, f.Simulator], [wrapper], [f.Simulator, wrapper] })
        {
            f.SetEntries(entries);
            Assert.Throws<TargetInvocationException>(() => f.Call(contract, "Replace", f.Simulator, wrapper));
            Assert.Equal(entries, f.Entries);
        }
        f.SetEntries(f.Simulator);
        var error = Assert.Throws<TargetInvocationException>(() => f.Contract(foreignMap: true));
        Assert.Contains("same current column map", error.GetBaseException().Message);
        Assert.Equal(new[] { f.Simulator }, f.Entries);
    }

    [Fact]
    public void ReplacementKeepsAnEqualButDistinctNeighborInPlace()
    {
        var f = new Fixture();
        var other = DispatchProxy.Create(NativeSoilFixture.T("TickSystem.IParallelTickableSingleton"),
            typeof(TickWithCustomEquality));
        var wrapper = f.Marker("soil");
        var contract = f.Contract();
        f.SetEntries(other, f.Simulator);
        f.Call(contract, "Replace", f.Simulator, wrapper);
        Assert.Same(other, f.Entries[0]);
        Assert.Same(wrapper, f.Entries[1]);
        f.Call(contract, "Replace", wrapper, f.Simulator);
        Assert.Same(other, f.Entries[0]);
        Assert.Same(f.Simulator, f.Entries[1]);
    }

    [Fact]
    public void TickGuardReadsTheCurrentScheduleAndRequiresExactlyOneMatch()
    {
        var f = new Fixture();
        var contract = f.Contract();
        var wrapper = f.Marker("soil");
        bool Installed() => (bool)f.Call(contract, "ContainsExactlyOnce", wrapper)!;

        Assert.False(Installed());
        f.SetEntries(wrapper);
        Assert.True(Installed());
        f.SetEntries(wrapper, wrapper);
        Assert.False(Installed());
        f.SetEntries(f.Simulator);
        Assert.False(Installed());
        f.SetEntries(f.Marker("other"), wrapper);
        Assert.True(Installed());
    }

    public class TickWithCustomEquality : DispatchProxy
    {
        public override bool Equals(object? obj) => obj is not null;
        public override int GetHashCode() => 0;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotSupportedException();
    }

    [Fact]
    public void RejectedSecondSourceLeavesTheOriginalTickAvailableForRetry()
    {
        var f = new Fixture();
        var runtime = RuntimeHelpers.GetUninitializedObject(NativeSoilFixture.Mod("Runtime.TimberbornFireRuntime"));
        var first = f.Source(runtime);
        var second = f.Source(runtime);
        f.SetEntries(f.Simulator);
        f.Call(first, "PostLoad");
        // A scheduler rebuild put Timberborn's original back before the first source unloaded.
        f.SetEntries(f.Simulator);
        var error = Assert.Throws<TargetInvocationException>(() => f.Call(second, "PostLoad"));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Same(f.Simulator, Assert.Single(f.Entries));
        Assert.Same(first, NativeSoilFixture.Field(runtime, "_nativeAshSoil"));
        f.Call(first, "Unload");
        f.Call(second, "PostLoad");
        Assert.NotSame(f.Simulator, Assert.Single(f.Entries));
        f.Call(second, "Unload");
        Assert.Same(f.Simulator, Assert.Single(f.Entries));
    }

    private sealed class Fixture
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private readonly NativeManagedTestContext _native = NativeManagedTestContext.ProxyContracts;
        internal readonly object Simulator = new NativeAshSoilSourceFixture().Simulator;
        internal readonly object Scheduler;
        internal readonly List<string> Events = new();
        private readonly object _soil, _indices, _columns;
        private readonly Type _parallel;
        internal Fixture()
        {
            Scheduler = New("TickSystem", "TickableSingletonService");
            _soil = New("SoilContaminationSystem", "SoilContaminationService");
            _indices = New("MapIndexSystem", "MapIndexService");
            _columns = Simulator.GetType().GetField("_threadSafeColumnTerrainMap", Flags)!.GetValue(Simulator)!;
            Set(_soil, "_soilContaminationSimulator", Simulator);
            foreach (var value in new[] { Simulator, _soil }) { Set(value, "_mapIndexService", _indices); Set(value, "_threadSafeColumnTerrainMap", _columns); }
            _parallel = T("TickSystem", "IParallelTickableSingleton");
            foreach (string name in new[] { "_parallelizer", "_snapshotCollector" })
                Set(Scheduler, name, NativePersistenceProxy.Create(Scheduler.GetType().GetField(name, Flags)!.FieldType, (_, _) => null));
        }
        internal object Marker(string name) => NativePersistenceProxy.Create(_parallel, (_, _) =>
        {
            Assert.True((bool)Get(Scheduler, "IsStartingParallelTick")!);
            Events.Add(name); return null;
        });
        internal object Source(object runtime) => Activator.CreateInstance(NativeSoilFixture.Mod("Ash.TimberbornNativeAshSoil"),
            runtime, _soil, Scheduler, _indices, _columns)!;
        internal object Contract(bool foreignMap = false) => Activator.CreateInstance(
            _native.LoadMod().GetType("Wildfire.Timberborn.Compatibility.TimberbornNativeSoilContract")!, Flags, null,
            [_soil, Scheduler, foreignMap ? New("MapIndexSystem", "MapIndexService") : _indices, _columns], null)!;
        internal void SetEntries(params object[] values)
        {
            var array = Array.CreateInstance(_parallel, values.Length);
            for (int i = 0; i < values.Length; i++) array.SetValue(values[i], i);
            var create = typeof(ImmutableArray).GetMethods().Single(method => method.Name == "CreateRange" && method.IsGenericMethod &&
                method.GetParameters().Length == 1 && method.GetParameters()[0].ParameterType.IsGenericType &&
                method.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(IEnumerable<>));
            Set(Scheduler, "_parallelTickableSingletons", create.MakeGenericMethod(_parallel).Invoke(null, [array]));
        }
        internal object[] Entries => ((IEnumerable)Scheduler.GetType().GetField("_parallelTickableSingletons", Flags)!.GetValue(Scheduler)!).Cast<object>().ToArray();
        internal object? Call(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Flags)!.Invoke(owner, args);
        internal object? Get(object owner, string name) => owner.GetType().GetProperty(name, Flags)!.GetValue(owner);
        private Type T(string assembly, string name) => _native.LoadNative("Timberborn." + assembly).GetType("Timberborn." + assembly + "." + name)!;
        private object New(string assembly, string name) => RuntimeHelpers.GetUninitializedObject(T(assembly, name));
        private static void Set(object owner, string name, object? value) => owner.GetType().GetField(name, Flags)!.SetValue(owner, value);
    }
}
