using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeOwnedBodyLivenessTests
{
    [Fact]
    public void BodyProbeUsesCurrentExactRegistryAndRejectsMissingOrInactiveNativeEntity()
    {
        using var native = new NativeManagedTestContext();
        var assembly = native.LoadNative("Timberborn.EntitySystem");
        var registryType = assembly.GetType("Timberborn.EntitySystem.EntityRegistry")!;
        var entityType = assembly.GetType("Timberborn.EntitySystem.EntityComponent")!;
        var registry = Activator.CreateInstance(registryType)!;
        var entries = (IDictionary)Field(registryType, "_entities").GetValue(registry)!;
        var probeType = native.LoadMod().GetType("Wildfire.Timberborn.Consequences.TimberbornOwnedBodyLiveness")!;
        var probe = Activator.CreateInstance(probeType, registry)!;
        var id = Guid.NewGuid();
        bool IsLive(Guid target) => (bool)probeType.GetMethod("IsLive")!.Invoke(probe, [target])!;
        string Presence() => probeType.GetMethod("ObservePresence")!.Invoke(probe, [id])!.ToString()!;
        Assert.False(IsLive(id)); Assert.Equal("Absent", Presence());
        var entity = RuntimeHelpers.GetUninitializedObject(entityType);
        Field(entityType, "<EntityId>k__BackingField").SetValue(entity, id);
        entries.Add(id, entity);
        Assert.Equal("Uninitialized", Presence());
        Assert.False(IsLive(id)); // Real native uninitialized state exits before Unity liveness.
        var state = Field(entityType, "_entityState");
        state.SetValue(entity, Enum.Parse(state.FieldType, "Deleted"));
        Assert.False(IsLive(id));
        Assert.Equal("Deleted", Presence());
        Field(entityType, "<EntityId>k__BackingField").SetValue(entity, Guid.NewGuid());
        Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => Presence()).InnerException);
        entries.Remove(id);
        Assert.False(IsLive(id));
        var error = Assert.Throws<TargetInvocationException>(() => IsLive(Guid.Empty));
        Assert.IsType<ArgumentException>(error.InnerException);
        // Positive initialized GameObject liveness remains controller-owned Unity/game QA.
    }

    [Fact]
    public void RegistryRevisionsNeverReuseAChangedOrReplacedIndex()
    {
        using var native = new NativeManagedTestContext();
        var assembly = native.LoadNative("Timberborn.EntitySystem");
        var registryType = assembly.GetType("Timberborn.EntitySystem.EntityRegistry")!;
        var entityType = assembly.GetType("Timberborn.EntitySystem.EntityComponent")!;
        var registry = Activator.CreateInstance(registryType)!;
        var other = Activator.CreateInstance(registryType)!;
        IDictionary Entries(object index) => (IDictionary)Field(registryType, "_entities").GetValue(index)!;
        var type = native.LoadMod().GetType("Wildfire.Timberborn.Runtime.NativeRegistryRevision")!;
        var capture = type.GetMethod("Capture", BindingFlags.NonPublic | BindingFlags.Static)!;
        var matches = type.GetMethod("Matches", BindingFlags.NonPublic | BindingFlags.Instance)!;
        object Read(object index) => capture.Invoke(null, [index])!;
        bool Same(object first, object next) => (bool)matches.Invoke(first, [next])!;

        var id = Guid.NewGuid();
        var entries = Entries(registry);
        var entity = RuntimeHelpers.GetUninitializedObject(entityType);
        var original = Read(registry);
        entries.Add(id, entity);
        var added = Read(registry);
        Assert.False(Same(original, added));
        Entries(other).Add(id, entity);
        Assert.False(Same(added, Read(other)));
        entries[id] = RuntimeHelpers.GetUninitializedObject(entityType);
        var replaced = Read(registry);
        Assert.False(Same(added, replaced));
        entries.Remove(id);
        Assert.False(Same(replaced, Read(registry)));
        entries.Add(id, entity);
        Assert.False(Same(added, Read(registry)));
        var restored = Read(registry);
        entries.Clear();
        Assert.False(Same(restored, Read(registry)));
        // The desktop test runtime allows in-place overwrites without
        // invalidating a dictionary enumerator. Even an unchanged index
        // must take the live lookup path on that runtime.
        entries.Add(id, entity);
        Assert.False(Same(Read(registry), Read(registry)));
    }

    [Fact]
    public void ReusedProjectionClearsBothReadersAcrossAllGuidSlots()
    {
        using var native = new NativeManagedTestContext();
        var provider = native.LoadMod().GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!;
        var projection = provider.GetNestedType("NativeProjection", BindingFlags.NonPublic)!;
        var bodies = Field(projection, "<Bodies>k__BackingField");
        object Layout()
        {
            var layout = RuntimeHelpers.GetUninitializedObject(projection);
            bodies.SetValue(layout, Array.CreateInstance(bodies.FieldType.GetElementType()!, 5));
            return layout;
        }

        var begin = projection.GetMethod("BeginBindings", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(begin);
        (bool[] Managed, Array Live) Read(object layout)
        {
            var checks = begin.Invoke(layout, [null, null])!;
            var type = checks.GetType();
            return ((bool[])type.GetProperty("Managed")!.GetValue(checks)!,
                (Array)type.GetProperty("Live")!.GetValue(checks)!);
        }

        var original = Layout();
        var prior = Read(original);
        Array.Fill(prior.Managed, true);
        var tree = Enum.Parse(prior.Live.GetType().GetElementType()!, "StandingTree");
        for (int i = 0; i < prior.Live.Length; i++) prior.Live.SetValue(tree, i);

        var other = Read(Layout());
        Assert.NotSame(prior.Managed, other.Managed);
        Assert.NotSame(prior.Live, other.Live);
        Assert.All(prior.Managed, flag => Assert.True(flag));
        Assert.All(prior.Live.Cast<object>(), match => Assert.Equal(tree, match));

        var next = Read(original);
        Assert.Same(prior.Managed, next.Managed);
        Assert.Same(prior.Live, next.Live);
        Assert.Equal(5, next.Managed.Length);
        Assert.Equal(5, next.Live.Length);
        Assert.All(next.Managed, flag => Assert.False(flag));
        Assert.All(next.Live.Cast<object>(), match => Assert.Equal("None", match.ToString()));
    }

    private static FieldInfo Field(Type type, string name) => type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
}
