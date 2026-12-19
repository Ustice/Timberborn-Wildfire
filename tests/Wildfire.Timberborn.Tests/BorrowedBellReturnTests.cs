using System.Collections;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed partial class BorrowedDutyRecoveryTests
{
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
        f.Call(f.Roots, "AttachCache", new List<object> { entity, bell }, Array.Empty<Type>());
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
