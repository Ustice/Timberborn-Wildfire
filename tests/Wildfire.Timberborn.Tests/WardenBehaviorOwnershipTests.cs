using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace Wildfire.Timberborn.Tests;

public sealed class WardenBehaviorOwnershipTests
{
    private static readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Fact]
    public void AdultTemplateProvidesOneBeaverOwnedWardenBehavior()
    {
        var providerType = Mod("Runtime.WildfireConfigurator+WardenTemplateModuleProvider");
        var provider = Activator.CreateInstance(providerType,
            RuntimeHelpers.GetUninitializedObject(Mod("FireResponse.WardenStationInventoryInitializer")),
            RuntimeHelpers.GetUninitializedObject(Mod("FireResponse.WardenEquipmentInventoryInitializer")))!;
        var modules = Array.CreateInstance(T("Timberborn.TemplateInstantiation", "TemplateModule"), 1);
        modules.SetValue(providerType.GetMethod("Get")!.Invoke(provider, null), 0);
        var factoryType = T("Timberborn.TemplateInstantiation", "TemplateInstantiatorProvider");
        var factory = Activator.CreateInstance(factoryType, null, null, modules)!;
        var instantiator = factoryType.GetMethod("Get")!.Invoke(factory, null)!;
        var specs = Array.CreateInstance(T("Timberborn.BlueprintSystem", "ComponentSpec"), 1);
        specs.SetValue(Activator.CreateInstance(T("Timberborn.Beavers", "AdultSpec")), 0);
        var blueprintType = T("Timberborn.BlueprintSystem", "Blueprint");
        var children = typeof(System.Collections.Immutable.ImmutableArray<>).MakeGenericType(blueprintType).GetField("Empty")!.GetValue(null)!;
        var blueprint = Activator.CreateInstance(blueprintType, "BeaverAdult", specs, children)!;
        object?[] args = [blueprint, null, null];
        instantiator.GetType().GetMethod("GetInstanceComponents", Flags)!.Invoke(instantiator, args);
        var types = ((IEnumerable)args[2]!).Cast<Type>().ToArray();
        Assert.Single(types, type => type.FullName == "Wildfire.Timberborn.FireResponse.WardenBehavior");
    }

    [Fact]
    public void NestedNativeWorkerTransferPreservesBeaverOwnerAndNativeJobFlag()
    {
        var behavior = Activator.CreateInstance(Mod("FireResponse.WardenBehavior"))!;
        var station = RuntimeHelpers.GetUninitializedObject(Mod("FireResponse.WardenStation"));
        var executor = Executor();
        var decision = behavior.GetType().GetMethod("Own", Flags)!.Invoke(behavior, [executor])!;
        var wrapped = decision.GetType().GetMethod("TransferNow")!.Invoke(null, [station, decision])!;
        Assert.Same(behavior, wrapped.GetType().GetProperty("Behavior")!.GetValue(wrapped));
        Assert.Same(executor, wrapped.GetType().GetProperty("Executor")!.GetValue(wrapped));
        Assert.Equal(false, wrapped.GetType().GetProperty("ShouldReturnToBehavior")!.GetValue(wrapped));
        var manager = Blank("Timberborn.BehaviorSystem", "BehaviorManager");
        Set(manager, "_runningBehavior", behavior);
        var worker = Blank("Timberborn.WorkSystem", "Worker");
        Set(worker, "_behaviorManager", manager);
        Assert.Equal(true, worker.GetType().GetProperty("JobRunning")!.GetValue(worker));
        Assert.True(T("Timberborn.WorkSystem", "IJobBehavior").IsAssignableFrom(behavior.GetType()));
        var release = behavior.GetType().GetMethod("Decide")!.Invoke(behavior, [null])!;
        Assert.Equal(true, release.GetType().GetProperty("ShouldReleaseNow")!.GetValue(release));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("WardenStation")]
    [InlineData("WardenBehavior")]
    public void NativeExecutorSaveIsIndependentButLoadRequiresResolvedBehavior(string? behaviorName)
    {
        bool behaviorSurvives = behaviorName is not null;
        var source = Executor();
        var sortie = Get(source, "_sortie")!;
        sortie.GetType().GetMethod("Restore")!.Invoke(sortie, [5, .75f]); // Returning, no station reference.
        var sourceManager = Blank("Timberborn.BehaviorSystem", "BehaviorManager");
        Set(sourceManager, "_runningExecutor", source);
        Set(sourceManager, "_runningExecutorElapsedTime", .25f);
        var world = new NativeEntityWorld(Native);
        var key = Activator.CreateInstance(T("Timberborn.WorldPersistence", "ComponentKey"), "BehaviorManager")!;
        object Component(object entity) =>
            entity.GetType().GetMethod("GetComponent", [key.GetType()])!.Invoke(entity, [key])!;
        var saved = world.SaveAdult(saver =>
            sourceManager.GetType().GetMethod("SaveRunningExecutor", Flags)!.Invoke(sourceManager, [saver, Component(saver)]));
        Assert.Equal("WardenExecutor", saved["BehaviorManager"]!["RunningExecutorId"]!.GetValue<string>());
        Assert.Equal(5, saved["Wildfire.WardenExecutor"]!["Phase"]!.GetValue<int>());

        var restored = Executor();
        var manager = Blank("Timberborn.BehaviorSystem", "BehaviorManager");
        Native.AttachComponents([manager, restored], T("Timberborn.BehaviorSystem", "IExecutor"));
        if (behaviorSurvives) Set(manager, "_runningBehavior", RuntimeHelpers.GetUninitializedObject(Mod("FireResponse." + behaviorName)));
        var loader = world.Loader(saved.Root.ToJsonString());
        manager.GetType().GetMethod("LoadRunningExecutor", Flags)!.Invoke(manager, [loader, Component(loader)]);
        Assert.Equal(behaviorSurvives ? 5 : 0, Convert.ToInt32(restored.GetType().GetProperty("Phase")!.GetValue(restored)));
        if (behaviorSurvives) Assert.Equal(.25f, Get(manager, "_runningExecutorElapsedTime"));
        var loaded = Get(restored, "_sortie")!;
        Assert.Equal(behaviorSurvives ? .75f : 0f, loaded.GetType().GetProperty("HoursInPhase")!.GetValue(loaded));
        Assert.Same(behaviorSurvives ? restored : null, Get(manager, "_runningExecutor"));
        // No Unity GameObject liveness, native deletion or movement is simulated here.
        // The null behavior is the native ReferenceSerializer missing-entity result established separately below.
    }

    [Theory]
    [InlineData(1, "Fetching")]
    [InlineData(2, "Approaching")]
    [InlineData(3, "Applying")]
    [InlineData(4, "AwaitingApplication")]
    [InlineData(5, "Returning")]
    [InlineData(6, "Retargeting")]
    public void PausedResaveKeepsTheTripWhenTheStationDisappears(int phase, string name)
    {
        const string key = "Wildfire.WardenExecutor";
        var components = NativeEntityWorld.AdultComponents();
        var trip = new JsonObject
        {
            ["Phase"] = phase, ["Hours"] = .03125f, ["Cell"] = 23,
            ["Station"] = Guid.NewGuid() + ":WardenStation",
            ["Approach"] = new JsonObject { ["X"] = 3.5f, ["Y"] = 1f, ["Z"] = 2.5f },
            ["Destination"] = new JsonObject { ["X"] = 6.5f, ["Y"] = 2f, ["Z"] = 7.5f }
        };
        components[key] = trip;
        var world = new NativeEntityWorld(Native);
        var actor = Executor();
        actor.GetType().GetMethod("Load")!.Invoke(actor, [world.Loader(components.Root.ToJsonString())]);
        Assert.Equal(name, actor.GetType().GetProperty("Phase")!.GetValue(actor)!.ToString());
        Assert.Null(Get(actor, "_station"));
        var saved = world.SaveAdult(saver => actor.GetType().GetMethod("Save")!.Invoke(actor, [saver]));
        trip.Remove("Station");
        Assert.True(JsonNode.DeepEquals(trip, saved[key]), saved.ToJsonString());
    }

    [Fact]
    public void NativeReferencesRetainWorkerMarkerWhenStationGuidHasDisappeared()
    {
        var registry = Activator.CreateInstance(T("Timberborn.EntitySystem", "EntityRegistry"))!;
        var references = Activator.CreateInstance(T("Timberborn.WorldPersistence", "ReferenceSerializer"), registry)!;
        var behaviorType = T("Timberborn.BehaviorSystem", "Behavior");
        var entityType = T("Timberborn.EntitySystem", "EntityComponent");
        var serializer = references.GetType().GetMethod("Of")!.MakeGenericMethod(behaviorType).Invoke(references, null)!;
        var station = RuntimeHelpers.GetUninitializedObject(Mod("FireResponse.WardenStation"));
        var behavior = Activator.CreateInstance(Mod("FireResponse.WardenBehavior"))!;
        var stationEntity = RuntimeHelpers.GetUninitializedObject(entityType);
        var workerEntity = RuntimeHelpers.GetUninitializedObject(entityType);
        var stationId = Guid.NewGuid();
        var workerId = Guid.NewGuid();
        Set(stationEntity, "<EntityId>k__BackingField", stationId);
        Set(workerEntity, "<EntityId>k__BackingField", workerId);
        Native.AttachComponents([stationEntity, station], behaviorType);
        Native.AttachComponents([workerEntity, behavior], behaviorType);
        // Supply surviving registry membership, rather than pretending to destroy Unity GameObjects.
        ((IDictionary)Get(registry, "_entities")!).Add(workerId, workerEntity);
        string Serialize(object value)
        {
            string? text = null;
            var saver = NativePersistenceProxy.Create(T("Timberborn.Persistence", "IValueSaver"), (method, args) =>
            {
                Assert.Equal("AsString", method.Name);
                text = (string)args[0]!; return null;
            });
            serializer.GetType().GetMethod("Serialize")!.Invoke(serializer, [value, saver]);
            return Assert.IsType<string>(text);
        }
        object Deserialize(string text)
        {
            var loader = NativePersistenceProxy.Create(T("Timberborn.Persistence", "IValueLoader"), (method, _) =>
                method.Name == "AsString" ? text : throw new NotSupportedException(method.Name));
            return serializer.GetType().GetMethod("Deserialize")!.Invoke(serializer, [loader])!;
        }
        string oldReference = Serialize(station), newReference = Serialize(behavior);
        Assert.StartsWith(stationId + ":", oldReference);
        Assert.StartsWith(workerId + ":", newReference);
        var missing = Deserialize(oldReference);
        Assert.Equal(true, missing.GetType().GetProperty("Obsolete")!.GetValue(missing));
        var retained = Deserialize(newReference);
        Assert.Equal(false, retained.GetType().GetProperty("Obsolete")!.GetValue(retained));
        Assert.Same(behavior, retained.GetType().GetProperty("Value")!.GetValue(retained));
    }

    private static object Executor()
    {
        var resources = Activator.CreateInstance(Mod("Resources.NativeResourceCoordinator"))!;
        var registry = Activator.CreateInstance(T("Timberborn.EntitySystem", "EntityRegistry"))!;
        var references = Activator.CreateInstance(T("Timberborn.WorldPersistence", "ReferenceSerializer"), registry)!;
        return Activator.CreateInstance(Mod("FireResponse.WardenExecutor"), null, null, resources, references, null)!;
    }
    private static Type T(string assembly, string name) => Native.LoadNative(assembly).GetType(assembly + "." + name)!;
    private static Type Mod(string name) => Native.LoadMod().GetType("Wildfire.Timberborn." + name)!;
    private static object Blank(string assembly, string name) => RuntimeHelpers.GetUninitializedObject(T(assembly, name));
    private static object? Get(object target, string field) => target.GetType().GetField(field, Flags)!.GetValue(target);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Flags)!.SetValue(target, value);
}
