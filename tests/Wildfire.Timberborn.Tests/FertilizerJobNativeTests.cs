using Wildfire.Core;
using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class FertilizerJobNativeTests
{
    private static readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WorkerKeepsTheDeliveryJobAndOnlyReturnsForSowing(bool sowing)
    {
        using var f = new Fixture();
        var behavior = Activator.CreateInstance(f.Stock.Mod("FertilizerBehavior"))!;
        var workplace = Activator.CreateInstance(f.Stock.Mod("FertilizerDesignationWorkplaceBehavior"), new object?[5])!;
        f.AssignPlot(sowing);
        var decision = f.Stock.Call(behavior, "Own", f.Executor)!;
        var wrapped = decision.GetType().GetMethod("TransferNow")!.Invoke(null, [workplace, decision])!;
        Assert.Same(behavior, f.Stock.Get(wrapped, "Behavior"));
        Assert.Same(f.Executor, f.Stock.Get(wrapped, "Executor"));
        Assert.Equal(sowing, f.Stock.Get(wrapped, "ShouldReturnToBehavior"));
        f.Set(f.Manager, "_runningBehavior", behavior);
        var worker = RuntimeHelpers.GetUninitializedObject(f.Stock.T("Timberborn.WorkSystem", "Worker"));
        f.Set(worker, "_behaviorManager", f.Manager);
        Assert.Equal(true, f.Stock.Get(worker, "JobRunning"));
        Assert.Equal(true, f.Stock.Get(f.Stock.Call(behavior, "Decide", new object?[] { null })!, "ShouldReleaseNow"));
    }

    [Fact]
    public void RepaintingALegacyOrderChangesOnlyTheNextDeliveryLimit()
    {
        using var f = new Fixture();
        var target = f.AssignPlot(maintain: false);
        var order = f.Stock.Get(target, "Order")!;
        f.Stock.Call(f.Orders, "Add", Fixture.Cell, true);
        Assert.Equal(true, f.Stock.Get(order, "IsCurrent"));
        Assert.Equal((byte)3, f.Stock.Get(target, "Limit"));
        f.Stock.Call(order, "Complete");
        Assert.Equal((byte)1, f.Stock.Get(f.ClaimPlot(), "Limit"));
    }

    [Fact]
    public void SaveCannotRedirectACancelledDeliveryToANewMarkOnTheSameTile()
    {
        using var f = new Fixture();
        f.AssignPlot();
        f.Phase(3);
        Assert.Equal(Fixture.Cell, f.SavedJob()["OrderCell"]!.GetValue<int>());
        f.Stock.Call(f.Orders, "Remove", Fixture.Cell);
        f.Stock.Call(f.Orders, "Add", Fixture.Cell, true);
        Assert.Equal(-1, f.SavedJob()["OrderCell"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(2, 3.875f)]
    [InlineData(3, 4f)]
    public void LoadedDeliveryKeepsTimeSpentFetchingAndWalkingAcrossPausedSaves(int phase, float hours)
    {
        using var f = new Fixture();
        f.AssignPlot();
        f.Phase(phase);
        f.Set(f.Executor, "_elapsedHours", hours);
        var job = f.SavedJob();
        Assert.Equal(hours, job["Hours"]?.GetValue<float>());

        using var restored = new Fixture();
        restored.Load(phase, Fixture.Cell, hours);
        Assert.True(JsonNode.DeepEquals(job, restored.SavedJob()));
        Assert.Empty(restored.Walk.Trace);
        Assert.Equal(0, restored.Stock.Consumption);
    }

    [Theory]
    [InlineData(-.01f)]
    [InlineData(4.01f)]
    public void InvalidDeliveryTimeCannotExtendOrReviveAJob(float hours)
    {
        using var f = new Fixture();
        var error = Assert.Throws<TargetInvocationException>(() => f.Load(2, Fixture.Cell, hours));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Empty(f.Walk.Trace);
        Assert.Equal(0, f.Stock.Consumption);
    }

    [Theory]
    [InlineData(2, null, null)] // Legacy delivery
    [InlineData(3, null, null)]
    [InlineData(2, 0, 0)]
    [InlineData(3, Fixture.Cell, Fixture.Cell)]
    [InlineData(2, -1, -1)] // Cancelled mark
    [InlineData(3, -1, -1)]
    [InlineData(1, Fixture.Cell, null)] // Pickup owns no delivery yet
    [InlineData(4, Fixture.Cell, null)] // Finished delivery
    public void SavingAgainBeforeTheFirstTickPreservesOnlyTheDeliveryDestination(int phase, int? input, int? expected)
    {
        using var f = new Fixture();
        f.Load(phase, input);
        var job = new JsonObject { ["Phase"] = phase };
        if (expected.HasValue) job["OrderCell"] = expected.Value;
        var saved = f.SavedJob();
        Assert.True(JsonNode.DeepEquals(job, saved), saved.ToJsonString());
        Assert.Equal(phase, f.CurrentPhase);
        Assert.Empty(f.Walk.Trace);
        Assert.Equal(0, f.Stock.Consumption);
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("phase")]
    [InlineData("exit")]
    public void PreparedActorBoundaryRejectsChangedNativeOwnershipBeforeAnyQuantityRead(string changed)
    {
        using var f = new Fixture();
        var target = f.AssignPlot();
        f.Phase(3);
        f.Stock.Call(f.Executor, "RequirePreparedActor", target); // Actual manager recognizes the executor.
        if (changed == "owner") f.Set(f.Manager, "_runningExecutor", null);
        if (changed == "phase") f.Phase(4);
        if (changed == "exit") f.Set(f.Executor, "_exited", true);
        var error = Assert.Throws<TargetInvocationException>(() => f.Stock.Call(f.Executor, "RequirePreparedActor", target));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal(0, f.Stock.Quantity(f.Stock.Inventory));
        Assert.Equal(0, f.Stock.Consumption);
        // This exercises the shared pre/post consumption ownership boundary, not positive Unity admission.
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActualManagerSaveLoadCancelsIntentWithoutEmployerOrMovement(bool behaviorSurvives)
    {
        using var f = new Fixture();
        f.Phase(3);
        var values = new Dictionary<object, object?>();
        object ObjectProxy(string name) => NativePersistenceProxy.Create(f.Stock.T("Timberborn.Persistence", name), (method, args) =>
        {
            if (method.Name == "Set") { values[args[0]!] = args[1]; return null; }
            if (method.Name == "Has") return values.ContainsKey(args[0]!);
            if (method.Name == "Get") return values[args[0]!];
            throw new NotSupportedException(method.Name);
        });
        var saver = NativePersistenceProxy.Create(f.Stock.T("Timberborn.WorldPersistence", "IEntitySaver"), (_, _) => ObjectProxy("IObjectSaver"));
        f.Stock.Call(f.Manager, "SaveRunningExecutor", saver, ObjectProxy("IObjectSaver"));
        Assert.NotEmpty(values);
        using var restored = new Fixture();
        restored.Set(restored.Manager, "_runningExecutor", null);
        Native.AttachComponents([restored.Manager, restored.Executor], restored.Stock.T("Timberborn.BehaviorSystem", "IExecutor"));
        if (behaviorSurvives)
            restored.Set(restored.Manager, "_runningBehavior", Activator.CreateInstance(restored.Stock.Mod("FertilizerBehavior")));
        int loads = 0;
        var loader = NativePersistenceProxy.Create(f.Stock.T("Timberborn.WorldPersistence", "IEntityLoader"), (_, _) =>
        { loads++; return ObjectProxy("IObjectLoader"); });
        restored.Stock.Call(restored.Manager, "LoadRunningExecutor", loader, ObjectProxy("IObjectLoader"));
        Assert.Equal(behaviorSurvives ? 1 : 0, loads);
        Assert.Equal(behaviorSurvives ? 3 : 0, restored.CurrentPhase);
        Assert.Empty(restored.Walk.Trace);
        Assert.Equal(0, restored.Stock.Quantity(restored.Stock.Inventory));
        if (behaviorSurvives)
        {
            Assert.Equal("Success", restored.Tick());
            Assert.Equal(0, restored.CurrentPhase);
            Assert.Equal(new[] { "stop", "release" }, restored.Walk.Trace);
        }
        // Native manager SaveRunningBehavior requires real Unity truth. This fixture supplies only its
        // resolved actor behavior; the full behavior-reference Save/Load pipeline remains an engine gate.
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoredIntentReleasesOnlyItsExactSourceReferenceWithoutConsumingCargo(bool foreignSource)
    {
        using var f = new Fixture();
        f.Stock.Give(f.Stock.Source);
        f.Stock.Give(f.Stock.Inventory);
        f.Stock.Call(f.Stock.Reserver, "ReserveExactStockAmount", f.Stock.Source, f.Stock.Amount());
        f.Stock.Call(f.Stock.Reserver, "ReserveCapacity", f.Stock.Source, f.Stock.Amount());
        f.Load(1);
        f.Set(f.Executor, "_source", foreignSource ? f.Stock.Inventory : f.Stock.Source);
        Assert.Equal("Success", f.Tick());
        Assert.Same(foreignSource ? f.Stock.Source : null, f.Stock.Get(f.Stock.Get(f.Stock.Reserver, "StockReservation")!, "Inventory"));
        Assert.Same(f.Stock.Source, f.Stock.Get(f.Stock.Get(f.Stock.Reserver, "CapacityReservation")!, "Inventory"));
        Assert.Equal(1, f.Stock.Quantity(f.Stock.Source));
        Assert.Equal(1, f.Stock.Quantity(f.Stock.Inventory));
        Assert.Equal(0, f.Stock.Consumption);
        Assert.False(f.Stock.Poisoned);
        // Actual native UnreserveStock clears this reference. Positive native reservation-counter
        // removal additionally requires Unity liveness and is not simulated here.
    }

    [Theory]
    [InlineData(2)] // Approaching
    [InlineData(3)] // Ready
    [InlineData(4)] // Ending
    public void InterruptedDeliveryCannotReleaseANewDoseAtTheOriginalStore(int phase)
    {
        using var f = new Fixture();
        // The save still names the original store after pickup. The satchel
        // already holds that dose, so even an identical booking is separate.
        f.Stock.Give(f.Stock.Inventory);
        f.Stock.Give(f.Stock.Source);
        f.Load(phase, -1);
        f.Set(f.Executor, "_source", f.Stock.Source);
        f.Stock.Call(f.Stock.Reserver, "ReserveExactStockAmount", f.Stock.Source, f.Stock.Amount());
        Assert.True(f.Stock.Reservation("Stock", f.Stock.Source));

        Assert.Equal("Success", f.Tick());
        Assert.Equal(0, f.CurrentPhase);
        Assert.True(f.Stock.Reservation("Stock", f.Stock.Source));
        Assert.Equal(1, f.Stock.Quantity(f.Stock.Inventory));
        Assert.Equal(1, f.Stock.Quantity(f.Stock.Source));
        Assert.Equal(0, f.Stock.Consumption);
        Assert.False(f.Stock.Poisoned);
    }

    [Theory]
    [MemberData(nameof(NativeFertilizerSatchelTests.ForeignDoses), MemberType = typeof(NativeFertilizerSatchelTests))]
    public void CancelledPickupLeavesReplacementBookingAtSameSource(string good, int quantity, bool fixedAmount, bool consume)
    {
        using var f = new Fixture();
        f.Stock.Give(f.Stock.Source);
        f.Load(1);
        f.Set(f.Executor, "_source", f.Stock.Source);
        f.Stock.SetReservation("Stock", f.Stock.Source, good, quantity, fixedAmount, consume);
        var replacement = f.Stock.Get(f.Stock.Reserver, "StockReservation");

        Assert.Equal("Success", f.Tick());
        Assert.Equal(0, f.CurrentPhase);
        Assert.Equal(replacement, f.Stock.Get(f.Stock.Reserver, "StockReservation"));
        Assert.Equal(1, f.Stock.Quantity(f.Stock.Source));
        Assert.False(f.Stock.Poisoned);
    }

    [Theory]
    [InlineData(FireSimAshApplicationOutcome.Full)]
    [InlineData(FireSimAshApplicationOutcome.Tainted)]
    [InlineData(FireSimAshApplicationOutcome.InvalidSurface)]
    public void RejectedPlantVisitReleasesOrderOnceAndKeepsDose(FireSimAshApplicationOutcome outcome)
    {
        using var f = new Fixture();
        f.Stock.Give(f.Stock.Inventory);
        var target = f.AssignPlot();
        f.Phase(3);
        object?[] args = [target, null, null];
        f.Stock.Call(f.Executor, "PrepareReceipts", args);
        var reject = Assert.IsType<Action<FireSimAshApplicationReceipt>>(args[2]);

        reject(new(Fixture.Cell, 1, 0, outcome));
        Assert.Equal(4, f.CurrentPhase);
        Assert.Equal(outcome, f.Stock.Get(f.Executor, "LastOutcome"));
        Assert.Throws<InvalidOperationException>(() => reject(new(Fixture.Cell, 1, 0, outcome)));
        Assert.Equal("Success", f.Tick());
        Assert.Equal("Success", f.Tick());
        Assert.Equal(0, f.CurrentPhase);
        Assert.Equal(new[] { "stop", "release" }, f.Walk.Trace);
        Assert.Equal(1, f.Stock.Quantity(f.Stock.Inventory));
        Assert.Equal(0, f.Stock.Consumption);
        f.ClaimPlot(); // A later worker can try the mark again.
    }

    [Fact]
    public void LatePickupOfferAfterDeathDoesNotReadWorkComponentsOrTakeStock()
    {
        using var f = new Fixture();
        f.Stock.Give(f.Stock.Source);
        f.Stock.Call(f.Actor, "KillCharacter");

        // The worker's hours and recovery components are deliberately absent.
        // Even diagnostic code must stop at the native death check.
        Assert.False(f.TryAssign(f.Stock.Source));
        f.ClaimPlot();
        Assert.Equal(1, f.Stock.Call(f.Stock.Source, "UnreservedAmountInStock", "FertileAsh"));
        Assert.Equal(0, f.Stock.Quantity(f.Stock.Inventory));
        Assert.Empty(f.Walk.Trace);
    }

    [Fact]
    public void MissingSourceCannotTurnANewOrderIntoARestoredDelivery()
    {
        using var f = new Fixture();
        f.Stock.Give(f.Stock.Inventory);
        Assert.False(f.TryAssign(source: null));
        Assert.Equal(1, f.Stock.Quantity(f.Stock.Inventory));
        Assert.Equal(0, f.CurrentPhase);
        f.ClaimPlot();
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void FailedFieldReadDuringResumeFreesPlotAndKeepsCarriedDose(int phase, bool throws)
    {
        using var f = new Fixture();
        var field = new NativeAshGrowthReadinessTests.Fixture();
        f.Set(f.Executor, "_field", field.New("FireSafety.FireSafetyField", field.Runtime, null, null, null));
        f.Load(phase, Fixture.Cell);
        f.Stock.Give(f.Stock.Inventory);
        field.OnTransport = () =>
        {
            Assert.Null(f.Stock.Call(f.Orders, "TryClaim", Fixture.Cell));
            if (throws) throw new IOException("Field read interrupted.");
            field.Revise(); // The observation no longer describes this revision.
        };

        if (throws)
            Assert.IsType<IOException>(Assert.Throws<TargetInvocationException>(() => f.TryAssign(source: null)).InnerException);
        else Assert.False(f.TryAssign(source: null));
        Assert.Equal(1, field.Reads);
        Assert.Equal(1, f.Stock.Quantity(f.Stock.Inventory));
        Assert.Equal(0, f.Stock.Consumption);
        Assert.Empty(f.Walk.Trace);
        f.ClaimPlot();
    }

    [Fact]
    public void ActualNativeDeathDuringCaptureContinuesTeardownAndCannotPublishSafeCapture()
    {
        using var f = new Fixture();
        f.Phase(1);
        int later = 0;
        var died = f.Actor.GetType().GetEvent("Died")!;
        died.AddEventHandler(f.Actor, Delegate.CreateDelegate(died.EventHandlerType!, f.Executor,
            f.Executor.GetType().GetMethod("OnDied", Flags)!));
        died.AddEventHandler(f.Actor, new EventHandler((_, _) => later++));
        f.Set(f.Executor, "_warn", new Action<string>(_ => throw new IOException("diagnostic")));
        Assert.Throws<TargetInvocationException>(() => f.Stock.Capture(() => f.Stock.Call(f.Actor, "KillCharacter")));
        Assert.Equal(1, later);
        Assert.True(f.Stock.Poisoned);
        Assert.Empty(f.Walk.Trace); // Busy cleanup did not bypass the native resource guard.
        Assert.Equal("Failure", f.Tick());
        Assert.Equal(0, f.Stock.Consumption);
        f.Stock.Call(f.Executor, "DeleteEntity");
        f.Stock.Call(f.Executor, "DeleteEntity");
        Assert.Equal(1, f.Walk.Unsubscriptions);
    }

    [Fact]
    public void ActualDyingFlagIsIndependentOfDeadState()
    {
        using var f = new Fixture();
        var living = Activator.CreateInstance(f.Stock.T("Timberborn.NaturalResourcesLifecycle", "LivingNaturalResource"))!;
        var dying = Activator.CreateInstance(f.Stock.T("Timberborn.NaturalResourcesLifecycle", "DyingNaturalResource"))!;
        f.Set(dying, "_livingNaturalResource", living);
        f.Stock.Call(dying, "OnStartedDying", dying, EventArgs.Empty);
        Assert.Equal(true, f.Stock.Get(dying, "IsDying"));
        Assert.Equal(false, f.Stock.Get(living, "IsDead"));
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativeFertilizerSatchelFixture Stock = new(Native);
        internal readonly TimberbornFireWalkTests.Fixture Walk = new();
        internal const int Cell = 12;
        internal readonly object Executor, Manager, Actor, Orders;
        internal Fixture()
        {
            Orders = Activator.CreateInstance(Stock.Mod("FertilizerOrders"))!;
            Executor = Activator.CreateInstance(Stock.Mod("FertilizerExecutor"), Stock.Resources, null, null, null, null, null)!;
            Manager = RuntimeHelpers.GetUninitializedObject(Stock.T("Timberborn.BehaviorSystem", "BehaviorManager"));
            Set(Manager, "_runningExecutor", Executor);
            Actor = Stock.ModelActorAwake();
            var mortal = RuntimeHelpers.GetUninitializedObject(Stock.T("Timberborn.MortalSystem", "Mortal"));
            Set(mortal, "_character", Actor);
            Set(Executor, "_manager", Manager); Set(Executor, "_mortal", mortal);
            Set(Executor, "_satchel", Stock.Satchel); Set(Executor, "_reserver", Stock.Reserver);
            Set(Executor, "_walk", Walk.Helper); Set(Executor, "_character", Actor);
        }

        private const string Component = "Wildfire.FertilizerJob";

        internal void Load(int phase, int? cell = null, float? hours = null)
        {
            var job = new JsonObject { ["Phase"] = phase };
            if (cell.HasValue) job["OrderCell"] = cell.Value;
            if (hours.HasValue) job["Hours"] = hours.Value;
            var state = NativeEntityWorld.AdultComponents();
            state[Component] = job;
            Stock.Call(Executor, "Load", new NativeEntityWorld(Native).Loader(state.Root.ToJsonString()));
        }

        internal JsonNode SavedJob() =>
            new NativeEntityWorld(Native).SaveAdult(saver => Stock.Call(Executor, "Save", saver))[Component]!;

        internal bool TryAssign(object? source)
        {
            var workplace = RuntimeHelpers.GetUninitializedObject(Stock.T("Timberborn.WorkSystem", "Workplace"));
            var plant = RuntimeHelpers.GetUninitializedObject(Stock.T("Timberborn.BlockSystem", "BlockObject"));
            var site = Activator.CreateInstance(Stock.Mod("FertilizerSite"), Flags, null, [Cell, plant], null);
            Stock.Call(Orders, "Add", Cell, true);
            var lease = Stock.Call(Orders, "TryClaim", Cell);
            Assert.NotNull(lease);
            return (bool)Stock.Call(Executor, "TryAssign", workplace, site, lease, source)!;
        }

        internal object AssignPlot(bool sowing = false, bool maintain = true)
        {
            Stock.Call(Orders, "Add", Cell, maintain);
            return ClaimPlot(sowing);
        }

        internal object ClaimPlot(bool sowing = false)
        {
            var lease = Stock.Call(Orders, "TryClaim", Cell);
            Assert.NotNull(lease);
            var trip = sowing ? RuntimeHelpers.GetUninitializedObject(Stock.Mod("PlantingTrip")) : null;
            // No live terrain is needed to exercise job ownership.
            var target = Activator.CreateInstance(Stock.Mod("FertilizerJobTarget"),
                null, null, trip, null, null, null, null, Cell, lease, null)!;
            Set(Executor, "_target", target);
            return target;
        }

        internal int CurrentPhase => Convert.ToInt32(Stock.Get(Executor, "Phase"));
        internal void Phase(int value) => Set(Executor, "<Phase>k__BackingField", Enum.ToObject(Stock.Mod("FertilizerJobPhase"), value));
        internal void Set(object target, string field, object? value) => NativeFertilizerSatchelFixture.Set(target, field, value);
        internal string Tick() => Stock.Call(Executor, "Tick", .01f)!.ToString()!;
        public void Dispose() => Stock.Dispose();
    }
}
