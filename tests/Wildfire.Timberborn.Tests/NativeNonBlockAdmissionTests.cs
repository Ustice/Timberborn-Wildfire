using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeNonBlockAdmissionTests
{
    [Fact]
    public void RebuildRechecksNonBlocksInOrderWithoutAllocatingACallbackPerEntity()
    {
        using var native = new NativeManagedTestContext();
        var system = native.LoadNative("Timberborn.EntitySystem");
        var entity = system.GetType("Timberborn.EntitySystem.EntityComponent", true)!;
        var block = native.LoadNative("Timberborn.BlockSystem").GetType("Timberborn.BlockSystem.BlockObject", true)!;
        var registry = Activator.CreateInstance(system.GetType("Timberborn.EntitySystem.EntityRegistry", true)!)!;
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var members = (IList)registry.GetType().GetField("_entitiesInInstantiationOrder", fields)!.GetValue(registry)!;
        const int count = 512;
        for (int i = 0; i < count; i++)
        {
            var resident = RuntimeHelpers.GetUninitializedObject(entity);
            native.AttachComponents([resident], block);
            members.Add(resident);
        }

        var type = native.LoadMod().GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider", true)!;
        var provider = RuntimeHelpers.GetUninitializedObject(type);
        type.GetField("_entities", fields)!.SetValue(provider, registry);
        var capture = type.GetMethod("CaptureBodies", fields)!;
        var grid = new FireGrid(1, 1, 1);
        object?[] args = [grid, Array.Empty<Guid>(), null];
        object Read() => capture.Invoke(provider, args)!;
        // Warm up native type lookup and the reflection invoker before counting.
        Read();
        Read();
        // Reject a block with no Guid, then measure the next valid capture.
        var last = members[count - 1]!;
        native.AttachComponents([last, RuntimeHelpers.GetUninitializedObject(block)]);
        var failure = Assert.Throws<TargetInvocationException>(() => Read());
        Assert.Contains("no settled Guid", Assert.IsType<InvalidOperationException>(failure.InnerException).Message);
        native.AttachComponents([last], block);

        long before = GC.GetAllocatedBytesForCurrentThread();
        var bodies = Read();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        var checks = bodies.GetType().GetProperty("OtherEntities")!.GetValue(bodies)!;
        var matches = checks.GetType().GetMethod("Matches", fields)!;
        bool Valid() => (bool)matches.Invoke(checks, null)!;
        int visits = 0;
        Func<bool> afterResidents = () => ++visits == 1;
        checks.GetType().GetMethod("RequireBlock", fields)!.Invoke(checks, [afterResidents]);
        Assert.True(Valid());
        Assert.False(Valid());
        Assert.Equal(2, visits);

        native.AttachComponents([last, RuntimeHelpers.GetUninitializedObject(block)]);
        Assert.False(Valid());
        Assert.Equal(2, visits); // The changed entity must stop the walk before the block check.

        // Allow the membership snapshot (8 bytes per reference) and the
        // growing check list (~32 bytes per resident), plus fixed overhead.
        // A second full set of body slots on each rebuild exceeds this budget.
        Assert.True(allocated < count * 46, $"Allocated {allocated} bytes for {count} non-blocks.");
    }
}
