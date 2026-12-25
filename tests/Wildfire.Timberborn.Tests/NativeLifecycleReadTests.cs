using System.Collections;
using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Consequences;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeLifecycleReadTests
{
    [Fact]
    public void LiveReadUsesOnlyTheCurrentOwnersAndTheirVerifiedInventoryBindings()
    {
        var grid = new FireGrid(2, 1, 1);
        var east = new TimberbornInitialMaterialBody(Guid.NewGuid(), "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), 1)], [], [], null);
        var west = new TimberbornInitialMaterialBody(Guid.NewGuid(), "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), 0)], [], [], null);
        var roles = new TimberbornInventoryDeclarationCapture([
            new(west.EntityId, []), new(east.EntityId, [new(TimberbornNativeInventoryRole.GoodStack, "Fruit")])]);
        var world = new TimberbornInitialWorldCapture(grid, [east, west], [], [], new(grid, [], [], []), roles);
        static TimberbornRetainedBodyObservation Observe(TimberbornInitialMaterialBody body,
            TimberbornBodyInventoryDeclarations declared)
        {
            Assert.Equal(body.EntityId, declared.EntityId);
            return new(declared, null, false, true, .5f, false, false, false);
        }
        var observation = new TimberbornOwnedRestoreObservation(world, Observe);
        Assert.Same(roles, observation.InventoryDeclarations);
        Assert.Same(world.Bodies, observation.RetainedBodies);
        Assert.Equal("Fruit", Assert.Single(observation.States.Single(s => s.EntityId == east.EntityId).Inventories).ComponentName);
        var snapshot = new TimberbornOwnedRestoreObservation(world, world.Bodies, observation.States);
        Assert.True(snapshot.SameReadings(observation));
        Assert.Throws<InvalidOperationException>(() => new TimberbornOwnedRestoreObservation(world,
            (body, _) => Observe(body, new(body.EntityId, []))));
    }

    [Theory]
    [InlineData("unchanged")]
    [InlineData("growth")]
    [InlineData("death")]
    [InlineData("exclusion")]
    [InlineData("tree-evidence")]
    [InlineData("crop-evidence")]
    [InlineData("empty-remnant")]
    [InlineData("harvest-stock")]
    [InlineData("inventory-declaration")]
    [InlineData("identity")]
    [InlineData("presence")]
    public void FinalLifecycleReadPreservesEveryStateAndHistoricalIdentityCheck(string change)
    {
        var id = Guid.NewGuid(); var retired = Guid.NewGuid(); var grid = new FireGrid(1, 1, 1);
        var body = new TimberbornInitialMaterialBody(id, "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), 0)], [], [], null);
        TimberbornRetainedBodyObservation State(bool changed) => new(
            changed && change == "identity" ? retired : id,
            changed && change == "exclusion" ? TimberbornInitialCaptureExclusion.TreeLeftover : null,
            changed && change == "death",
            !(changed && change == "tree-evidence"),
            changed && change == "inventory-declaration" ? [new(TimberbornNativeInventoryRole.GoodStack, "GoodStack")] : [],
            changed && change == "growth" ? 0.75f : 0.5f,
            changed && change == "crop-evidence",
            changed && change == "empty-remnant",
            changed && change == "harvest-stock");
        var world = new TimberbornInitialWorldCapture(grid, [body], [], [], new(grid, [], [], []));
        var observed = new TimberbornOwnedLifecycleObservation(new(world, [body], [State(false)]),
            [new(id, TimberbornOwnedBodyPresence.Live), new(retired, TimberbornOwnedBodyPresence.Absent)]);
        int bodiesRead = 0, identitiesRead = 0;
        void Verify() => observed.RequireLifecycleUnchanged((current, declarations) =>
        {
            Assert.Equal(id, declarations.EntityId);
            Assert.Same(body, current); bodiesRead++; return State(true);
        }, identity =>
        {
            identitiesRead++;
            return identity == id || change == "presence" ? TimberbornOwnedBodyPresence.Live : TimberbornOwnedBodyPresence.Absent;
        });
        if (change == "unchanged")
        {
            Verify(); Assert.Equal(1, bodiesRead); Assert.Equal(2, identitiesRead);
        }
        else Assert.Throws<InvalidOperationException>(Verify);
    }

    private static object ReadLifecycle(object provider, params Guid[] history) =>
        provider.GetType().GetMethod("ReadLifecycleDuringScope", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(provider, [new FireGrid(1, 1, 6), history, null])!;

    [Theory]
    [InlineData("full")]
    [InlineData("short")]
    [InlineData("historical-owner")]
    public void RejectedNativeReadRequiresFreshCaptureBeforeReuse(string check)
    {
        var environment = new NativeEnvironmentFixture();
        var native = NativeEnvironmentFixture.Context;
        var registry = Activator.CreateInstance(native.LoadNative("Timberborn.EntitySystem").GetType("Timberborn.EntitySystem.EntityRegistry")!)!;
        var mod = native.LoadMod();
        var guard = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
        var provider = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!,
            registry, environment.NativeProvider, guard)!;
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        var dispatch = guard.GetType().GetMethod("ExcludeSavesDuringDispatch", members)!;
        var read = guard.GetType().GetMethod("CaptureDuringDispatch", members)!.MakeGenericMethod(typeof(object));
        var retired = Guid.NewGuid();
        object Observe() => ReadLifecycle(provider, retired);
        Action? Short(object state) => (Action?)state.GetType().GetProperty("FinishPurePlan", members)!.GetValue(state);
        Action? escaped = null;
        Action run = () =>
        {
            Func<object> first = () =>
            {
                var state = Observe();
                Assert.Null(Short(state));
                ((Action)state.GetType().GetProperty("ValidateUnchanged")!.GetValue(state)!)();
                return state;
            };
            read.Invoke(guard, [first]);
            Func<object> repeat = () =>
            {
                var state = Observe();
                escaped = Short(state);
                Assert.NotNull(escaped);
                escaped();
                return state;
            };
            read.Invoke(guard, [repeat]);
            Func<object> later = () => Assert.Throws<InvalidOperationException>(escaped!);
            read.Invoke(guard, [later]);

            // Reject a late change even after two successful reads.
            // Restoring the exact same list must not revive the rejected capture.
            Func<object> changed = () =>
            {
                var state = Observe();
                var finish = check == "short" ? Short(state)
                    : (Action?)state.GetType().GetProperty("ValidateUnchanged")!.GetValue(state);
                Assert.NotNull(finish);
                var revert = check == "historical-owner" ? RestoreHistoricalOwner(registry, retired) : AppendMember(registry);
                try { Assert.Throws<InvalidOperationException>(finish); }
                finally { revert(); }
                return state;
            };
            read.Invoke(guard, [changed]);
            read.Invoke(guard, [first]);
            read.Invoke(guard, [repeat]);
        };
        dispatch.Invoke(guard, [run]);
        Assert.Throws<InvalidOperationException>(escaped!);
        Assert.Null(Short(guard.GetType().GetMethod("CaptureAtRest")!.MakeGenericMethod(typeof(object))
            .Invoke(guard, [(Func<object>)Observe])!));
    }

    private static Action AppendMember(object registry)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var entities = (IList)registry.GetType().GetField("_entitiesInInstantiationOrder", fields)!.GetValue(registry)!;
        entities.Add(null);
        return () => entities.RemoveAt(entities.Count - 1);
    }

    // Membership stays fixed. Only the final lifecycle reread can see
    // that an absent historical owner has reappeared in the ID index.
    private static Action RestoreHistoricalOwner(object registry, Guid retired)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var entries = (IDictionary)registry.GetType().GetField("_entities", fields)!.GetValue(registry)!;
        var type = registry.GetType().Assembly.GetType("Timberborn.EntitySystem.EntityComponent")!;
        var entity = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        type.GetField("<EntityId>k__BackingField", fields)!.SetValue(entity, retired);
        entries.Add(retired, entity);
        return () => entries.Remove(retired);
    }

    [Theory]
    [InlineData("unchanged")]
    [InlineData("water")]
    [InlineData("soil")]
    [InlineData("parallel-tick")]
    [InlineData("membership")]
    public void NativeFinalReadChecksTheCapturedWorldAfterStaging(string change)
    {
        var environment = new NativeEnvironmentFixture();
        var native = NativeEnvironmentFixture.Context;
        var registry = Activator.CreateInstance(native.LoadNative("Timberborn.EntitySystem").GetType("Timberborn.EntitySystem.EntityRegistry")!)!;
        var mod = native.LoadMod();
        var guard = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
        var provider = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!,
            registry, environment.NativeProvider, guard)!;
        Func<object> scope = () =>
        {
            var read = ReadLifecycle(provider);
            switch (change)
            {
                case "water": environment.SetWaterDepth(13, 2); break;
                case "soil": environment.Moisture[13] = 9; break;
                case "parallel-tick": environment.TickFinished = false; break;
                case "membership": ((IList)registry.GetType().GetField("_entitiesInInstantiationOrder", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(registry)!).Add(null); break;
            }
            var validate = (Action)read.GetType().GetProperty("ValidateUnchanged")!.GetValue(read)!;
            if (change == "unchanged") validate();
            else Assert.Throws<InvalidOperationException>(validate);
            return read;
        };
        guard.GetType().GetMethod("CaptureAtRest")!.MakeGenericMethod(typeof(object)).Invoke(guard, [scope]);
        guard.GetType().GetMethod("ThrowIfSaveUnsafe")!.Invoke(guard, null);
    }
}
