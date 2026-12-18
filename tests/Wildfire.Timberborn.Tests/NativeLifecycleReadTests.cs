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

    private static object ReadLifecycle(object provider) =>
        provider.GetType().GetMethod("ReadLifecycleDuringScope", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(provider, [new FireGrid(1, 1, 6), Array.Empty<Guid>(), null])!;

    [Fact]
    public void ShortNativeCheckRequiresAProjectionMatchAndTheSameDispatchCapture()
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
        object Observe() => ReadLifecycle(provider);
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
        };
        dispatch.Invoke(guard, [run]);
        Assert.Throws<InvalidOperationException>(escaped!);
        Assert.Null(Short(guard.GetType().GetMethod("CaptureAtRest")!.MakeGenericMethod(typeof(object))
            .Invoke(guard, [(Func<object>)Observe])!));
    }

    [Fact]
    public void CompleteWalkFillsOnlyUnobservedSlotsAndSealsTheArrayBeforeCallbacks()
    {
        var grid = new FireGrid(2, 1, 1);
        var trees = Enumerable.Range(0, 2).Select(i => new TimberbornInitialMaterialBody(
            Guid.NewGuid(), "Pine", TimberbornInitialBodyShape.Tree, [new(new(0, 0, 0), i)], [], [], null)).ToArray();
        var roles = new TimberbornInventoryDeclarationCapture(trees.Select(tree =>
            new TimberbornBodyInventoryDeclarations(tree.EntityId, [])));
        var world = new TimberbornInitialWorldCapture(grid, trees, [], [], new(grid, [], [], []), roles);
        static TimberbornRetainedBodyObservation Read(TimberbornBodyInventoryDeclarations row) =>
            new(row, null, false, true, .5f, false, false, false);

        var staged = new LifecycleReadings(roles);
        var second = Read(roles.Bodies[1]);
        // A late change removed a tentative reading for the other slot.
        staged.Record(0, second);
        staged.Record(1, second);
        staged.Forget(0);
        var filled = new List<int>();
        var observation = new TimberbornOwnedRestoreObservation(world, staged, (index, body, row) =>
        {
            filled.Add(index);
            Assert.Equal(body.EntityId, row.EntityId);
            Assert.Throws<InvalidOperationException>(() => staged.Record(1, second));
            return Read(row);
        });
        Assert.Equal([0], filled);
        Assert.Same(second, observation.States[1]);
        Assert.True(observation.SameReadings(new(world, (_, row) => Read(row))));
        Assert.Throws<InvalidOperationException>(() => staged.Take(roles));
    }

    [Fact]
    public void StagedRowsCannotMoveToAnotherOwnerOrUseEquivalentButUnverifiedDeclarations()
    {
        var grid = new FireGrid(1, 1, 1);
        var tree = new TimberbornInitialMaterialBody(Guid.NewGuid(), "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), 0)], [], [], null);
        var stack = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.GoodStack, "Fruit");
        var roles = new TimberbornInventoryDeclarationCapture([new(tree.EntityId, [stack])]);
        var world = new TimberbornInitialWorldCapture(grid, [tree], [], [], new(grid, [], [], []), roles);
        void Check(LifecycleReadings staged) =>
            Assert.Throws<InvalidOperationException>(() => new TimberbornOwnedRestoreObservation(world, staged,
                (_, _, _) => throw new Xunit.Sdk.XunitException("Unexpected fallback")));

        Check(new LifecycleReadings(new(roles.Bodies)));
        foreach (var id in new[] { Guid.NewGuid(), tree.EntityId })
        {
            var rows = new LifecycleReadings(roles);
            rows.Record(0, new(new TimberbornBodyInventoryDeclarations(id, [stack]), null, false, true, .5f, false, false, false));
            Check(rows);
        }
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
