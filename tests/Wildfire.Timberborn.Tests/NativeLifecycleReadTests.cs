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
        var snapshot = new TimberbornOwnedRestoreObservation(world, world.Bodies.Reverse(), observation.States.Reverse());
        Assert.True(snapshot.SameReadings(observation));
        Assert.NotSame(roles, snapshot.InventoryDeclarations);
        for (int i = 0; i < roles.Bodies.Count; i++)
            Assert.Same(roles.Bodies[i], snapshot.InventoryDeclarations.Bodies[i]);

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

    private sealed record FinalChecks(Action Full, Action? Short, object Observation);

    // Keep native reflection at the fixture boundary. Each Capture runs in a
    // distinct exclusion window even when the outer dispatch stays open.
    private sealed class NativeDispatch
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly object _guard;
        private readonly object _provider;
        public object Registry { get; }
        public NativeEnvironmentFixture Environment { get; } = new();

        public NativeDispatch()
        {
            var native = NativeEnvironmentFixture.Context;
            var mod = native.LoadMod();
            Registry = Activator.CreateInstance(native.LoadNative("Timberborn.EntitySystem").GetType("Timberborn.EntitySystem.EntityRegistry")!)!;
            _guard = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
            _provider = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!,
                Registry, Environment.NativeProvider, _guard)!;
        }

        public void Dispatch(Action run) =>
            _guard.GetType().GetMethod("ExcludeSavesDuringDispatch", Members)!.Invoke(_guard, [run]);

        public void Capture(Action run) => InvokeCapture("CaptureDuringDispatch", run);

        public void AtRest(Action run)
        {
            InvokeCapture("CaptureAtRest", run);
            _guard.GetType().GetMethod("ThrowIfSaveUnsafe")!.Invoke(_guard, null);
        }

        private void InvokeCapture(string method, Action run)
        {
            Func<bool> capture = () => { run(); return true; };
            _guard.GetType().GetMethod(method, Members | BindingFlags.Public)!.MakeGenericMethod(typeof(bool))
                .Invoke(_guard, [capture]);
        }

        public FinalChecks Observe(params Guid[] history)
        {
            var state = _provider.GetType().GetMethod("ReadLifecycleDuringScope", Members)!
                .Invoke(_provider, [new FireGrid(1, 1, 6), history, null])!;
            return new((Action)state.GetType().GetProperty("ValidateUnchanged")!.GetValue(state)!,
                (Action?)state.GetType().GetProperty("FinishPurePlan", Members)!.GetValue(state),
                state.GetType().GetProperty("Observation")!.GetValue(state)!);
        }

        public bool MatchesIndependentRead(FinalChecks read)
        {
            var fresh = _provider.GetType().GetMethod("CaptureForLifecycleDuringScope", Members)!
                .Invoke(_provider, [new FireGrid(1, 1, 6), Array.Empty<Guid>()])!;
            return (bool)fresh.GetType().GetMethod("SameReadings", Members)!.Invoke(fresh, [read.Observation])!;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FullReadCannotPublishFromAnExpiredDispatchCapture(bool warm)
    {
        var native = new NativeDispatch();
        native.Dispatch(() =>
        {
            if (warm) native.Capture(() => native.Observe().Full());

            Action? delayed = null;
            native.Capture(() =>
            {
                var read = native.Observe();
                Assert.Equal(warm, read.Short is not null);
                delayed = read.Full;
            });
            native.Capture(() =>
            {
                Assert.Throws<InvalidOperationException>(delayed!);
                var next = native.Observe();
                Assert.Null(next.Short);
                next.Full();
            });
        });
    }

    [Fact]
    public void IndependentReadAfterLiveReuseSeesNewFieldsWithoutChangingTheEarlierObservation()
    {
        var native = new NativeDispatch();
        FinalChecks? live = null;
        native.Dispatch(() =>
        {
            native.Capture(() => native.Observe().Full());
            native.Capture(() =>
            {
                live = native.Observe();
                Assert.NotNull(live.Short);
                live.Short();
            });
        });

        Assert.NotNull(live);
        native.AtRest(() =>
        {
            Assert.True(native.MatchesIndependentRead(live));
            native.Environment.Moisture[13] = 2;
            Assert.False(native.MatchesIndependentRead(live));
            native.Environment.Moisture[13] = 12;
            Assert.True(native.MatchesIndependentRead(live));
        });
    }

    [Fact]
    public void ReusingOwnersStillValidatesCurrentWaterAndDiscardsFailedPlans()
    {
        var native = new NativeDispatch();
        native.Dispatch(() =>
        {
            native.Capture(() => native.Observe().Full());
            native.Environment.SetWaterDepth(13, 2);
            native.Capture(() =>
            {
                var next = native.Observe();
                Assert.NotNull(next.Short);
                next.Full();
            });
            native.Capture(() =>
            {
                var staged = native.Observe();
                Assert.NotNull(staged.Short);
                native.Environment.SetWaterDepth(13, 1.5f);
                Assert.Throws<InvalidOperationException>(staged.Full);
            });
            native.Capture(() =>
            {
                var retry = native.Observe();
                Assert.Null(retry.Short);
                retry.Full();
            });
        });
    }

    [Theory]
    [InlineData("full")]
    [InlineData("short")]
    [InlineData("historical-owner")]
    public void RejectedNativeReadRequiresFreshCaptureBeforeReuse(string check)
    {
        var native = new NativeDispatch();
        var retired = Guid.NewGuid();
        Action? escaped = null;
        void Fresh()
        {
            var read = native.Observe(retired);
            Assert.Null(read.Short);
            read.Full();
        }
        void Repeat()
        {
            escaped = native.Observe(retired).Short;
            Assert.NotNull(escaped);
            escaped();
        }

        native.Dispatch(() =>
        {
            native.Capture(Fresh);
            native.Capture(Repeat);
            native.Capture(() => Assert.Throws<InvalidOperationException>(escaped!));

            // Restoring the exact same list must not revive the rejected capture.
            native.Capture(() =>
            {
                var read = native.Observe(retired);
                var finish = check == "short" ? read.Short : read.Full;
                Assert.NotNull(finish);
                var revert = check == "historical-owner" ? RestoreHistoricalOwner(native.Registry, retired) : AppendMember(native.Registry);
                try { Assert.Throws<InvalidOperationException>(finish); }
                finally { revert(); }
            });
            native.Capture(Fresh);
            native.Capture(Repeat);
        });
        Assert.Throws<InvalidOperationException>(escaped!);
        native.AtRest(() => Assert.Null(native.Observe(retired).Short));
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
        var native = new NativeDispatch();
        native.AtRest(() =>
        {
            var read = native.Observe();
            switch (change)
            {
                case "water": native.Environment.SetWaterDepth(13, 2); break;
                case "soil": native.Environment.Moisture[13] = 9; break;
                case "parallel-tick": native.Environment.TickFinished = false; break;
                case "membership": AppendMember(native.Registry); break;
            }
            if (change == "unchanged") read.Full();
            else Assert.Throws<InvalidOperationException>(read.Full);
        });
    }
}
