using System.Reflection;
using System.Text.Json.Nodes;

namespace Wildfire.Timberborn.Tests;

public sealed class BorrowedDutyPersistenceTests
{
    private const string EmptyWorld = """
        {"GameVersion":"1.1.2.9-2ca4f6e-xsm","Singletons":{},"Entities":[{
          "Id":"ef995a26-980c-475c-8be8-30e2c1a0159d","Template":"Fixture.Adult","Components":{}
        }]}
        """;
    private const string Component = "Wildfire.BorrowedDutyExecutor";
    private static JsonNode Components(string json) => JsonNode.Parse(json)!["Entities"]![0]!["Components"]!;

    [Fact]
    public void MissingStoreKeepsTheReturnJobAndGearUntilAnUnassignedLoad()
    {
        using var native = new NativeManagedTestContext();
        var world = new NativeEntityWorld(native);
        var mod = native.LoadMod();
        var type = mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyBehavior")!;
        var resources = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
        var registry = Activator.CreateInstance(native.LoadNative("Timberborn.EntitySystem")
            .GetType("Timberborn.EntitySystem.EntityRegistry")!);
        var references = Activator.CreateInstance(native.LoadNative("Timberborn.WorldPersistence")
            .GetType("Timberborn.WorldPersistence.ReferenceSerializer")!, registry);
        var behavior = Activator.CreateInstance(type, resources, references, null)!;
        const string binding = "Wildfire.BorrowedReturn";
        var state = Components(EmptyWorld);
        var job = new JsonObject
        {
            ["Version"] = 1, ["Assigned"] = true,
            ["Destination"] = "2997d753-1065-4596-91af-50eeb683028e:Stockpile"
        };
        state[binding] = job;

        void RoundTrip(bool assigned, bool tank)
        {
            var loader = world.Loader(state.Root.ToJsonString());
            type.GetMethod("Load")!.Invoke(behavior, [loader]);
            var saved = world.Save(EmptyWorld, saver => type.GetMethod("Save")!.Invoke(behavior, [saver]));
            var expected = new JsonObject { ["Version"] = 1, ["Assigned"] = assigned };
            if (tank) expected["WardenTank"] = true;
            Assert.True(JsonNode.DeepEquals(expected, Components(saved)[binding]), saved);
        }

        RoundTrip(true, false);
        job["WardenTank"] = true;
        RoundTrip(true, true);
        job["Assigned"] = false;
        RoundTrip(false, false); // Ignore stale gear and destination when there is no job.
        job["Assigned"] = true;
        job["WardenTank"] = false;
        job.Remove("Destination");
        RoundTrip(true, false);
        state.AsObject().Remove(binding);
        RoundTrip(false, false);
    }

    [Theory]
    [InlineData(1, false, false, 0, 3)] // Unversioned point walks
    [InlineData(2, false, false, 0, 3)]
    [InlineData(2, false, true, 3, 3)]  // Independent recovery
    [InlineData(3, false, false, 0, 3)]
    [InlineData(3, false, true, 3, 3)]
    [InlineData(3, true, false, 3, 7)]  // Delivery includes the walk home
    [InlineData(3, true, true, -1, -1)] // Conflicting jobs
    [InlineData(4, false, false, -1, -1)] // Unknown version
    public void SavedDutyAcceptsOnlyItsOwnPhasesAndKeepsItsJobOnResave(
        int version, bool water, bool recovery, int first, int last)
    {
        using var native = new NativeManagedTestContext();
        var world = new NativeEntityWorld(native);
        var mod = native.LoadMod();
        var type = mod.GetType("Wildfire.Timberborn.FireBell.BorrowedDutyExecutor")!;
        var resources = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
        var state = Components(EmptyWorld);
        var job = new JsonObject { ["Hours"] = .75f, ["Cancel"] = true };
        static JsonObject Position(float x) => new() { ["X"] = x, ["Y"] = 2f, ["Z"] = 3.5f };
        job["Origin"] = Position(1.5f);
        job["Point"] = Position(2.5f);
        job["Destination"] = Position(3.5f);
        if (version > 1) job["Version"] = version;
        if (version >= 2) job["ReturnOnly"] = recovery;
        if (version >= 3) job["WaterSortie"] = water;
        state[Component] = job;

        for (int phase = 0; phase <= 8; phase++)
        {
            job["Phase"] = phase;
            var loader = world.Loader(state.Root.ToJsonString());
            var actor = Activator.CreateInstance(type, null, resources, null, null, null)!;
            void Load() => type.GetMethod("Load")!.Invoke(actor, [loader]);
            if (phase < first || phase > last)
            {
                var error = Assert.Throws<TargetInvocationException>(Load);
                Assert.IsType<InvalidOperationException>(error.InnerException);
                continue;
            }

            Load();
            Assert.Equal(phase != 0, type.GetField("_restored", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(actor));
            if (phase == 0) Assert.Equal("Success", type.GetMethod("Tick")!.Invoke(actor, [.01f])!.ToString());

            // Save again before the first worker tick. All three jobs use
            // phase 3, even when the return inventory has disappeared.
            var saved = world.Save(EmptyWorld, saver => type.GetMethod("Save")!.Invoke(actor, [saver]));
            var expected = job.DeepClone();
            expected["Version"] = 3;
            expected["ReturnOnly"] = recovery;
            expected["WaterSortie"] = water;
            Assert.True(JsonNode.DeepEquals(expected, Components(saved)[Component]), saved);
        }
    }
}
