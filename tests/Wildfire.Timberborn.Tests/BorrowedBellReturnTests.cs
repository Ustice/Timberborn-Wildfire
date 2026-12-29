using System.Collections;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed partial class BorrowedDutyRecoveryTests
{
    [Fact]
    public void IndependentDepositFreesTheSamePlaceWithOrWithoutReload()
    {
        using var f = new Fixture();
        var bell = RuntimeHelpers.GetUninitializedObject(f.Mod("FireBellStation"));
        var empty = WaterExecutor(f, 3);
        var delivery = WaterExecutor(f, 6);
        var carrier = WaterExecutor(f, 7);
        var replacement = WaterExecutor(f, 4);
        var extra = WaterExecutor(f, 4);

        object Crew() => Activator.CreateInstance(f.Mod("BrigadeAssignments"))!;
        bool Join(object crew, object worker) => (bool)f.Call(crew, "TryRejoin", worker, bell)!;
        var live = Crew();
        Assert.True(Join(live, empty) && Join(live, delivery) && Join(live, carrier));
        Assert.False(Join(live, replacement));

        // Timberborn can start the independent deposit on the same executor
        // before the bell sees an idle frame. Only the empty walk still counts.
        f.Call(carrier, "RestoreDuty", 3, .25f, false, false, true);
        var reloaded = Crew();
        Assert.True(Join(reloaded, empty) && Join(reloaded, delivery));
        foreach (var crew in new[] { live, reloaded })
        {
            Assert.Equal(2, f.Call(crew, "CountAt", bell));
            Assert.True(Join(crew, replacement));
            Assert.False(Join(crew, extra));
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void EmptyWalkHomeKeepsOnlyItsSurvivingBellOnLoad(bool survives, bool recalled)
    {
        using var f = new Fixture();
        var stationId = Guid.NewGuid();
        var entity = RuntimeHelpers.GetUninitializedObject(f.Type("Timberborn.EntitySystem", "EntityComponent"));
        Set(entity, "<EntityId>k__BackingField", stationId);
        var registry = Activator.CreateInstance(f.Type("Timberborn.EntitySystem", "EntityRegistry"))!;
        var references = Activator.CreateInstance(f.Type("Timberborn.WorldPersistence", "ReferenceSerializer"), registry)!;
        var bell = RuntimeHelpers.GetUninitializedObject(f.Mod("FireBellStation"))!;
        f.Native.AttachComponents([entity, bell]);
        if (survives) ((IDictionary)Get(registry, "_entities")!).Add(stationId, entity);

        var source = WaterExecutor(f, 3);
        if (recalled) f.Call(source, "RequestCancel");
        var state = f.NewSerialized();
        var saver = Activator.CreateInstance(f.Type("Timberborn.WorldPersistence", "EntitySaver"), state)!;
        f.Call(source, "Save", saver);
        // Write a native reference as it appears on disk. Only the game can supply
        // a live GameObject for the save and post-initialization checks.
        var component = f.Call(saver, "GetComponent", Get(source, "Key"))!;
        var key = Activator.CreateInstance(f.Type("Timberborn.Persistence", "PropertyKey`1").MakeGenericType(typeof(string)), "ReturningBell")!;
        component.GetType().GetMethod("Set", [key.GetType(), typeof(string)])!.Invoke(component, [key, stationId.ToString()]);

        var restored = WaterExecutor(f, 0);
        Set(restored, "_references", references);
        f.Call(restored, "Load", f.Loader(state));
        Assert.Equal(survives, f.Call(restored, "get_Rejoining"));
        Assert.Equal("Returning", f.Call(restored, "get_Phase")!.ToString());
        Assert.Null(Get(restored, "_deliveryOnLoad"));
        Assert.Null(Get(restored, "_waterTrip"));
    }
}
