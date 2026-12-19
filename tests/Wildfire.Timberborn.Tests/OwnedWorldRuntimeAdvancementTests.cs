using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Theory]
    [InlineData(nameof(RuntimeHandoffPreservesPendingWaterAndSpentMaterial))]
    [InlineData(nameof(FolktailsHomeRepairSurvivesReload))]
    [InlineData(nameof(IronTeethHomeRepairSurvivesReload))]
    [InlineData(nameof(InterruptedPaymentBlocksSaveAndRetry))]
    [InlineData(nameof(ActiveHeatWrongOwnerWrongPriceAndUncertainReceiptCannotSpendTheOrder))]
    [InlineData(nameof(RuntimePlanningFailureRemainsUnpublishedAndRetryable))]
    [InlineData(nameof(RuntimeDeferredHandoffCannotSpendWaterOrSkipReconciliation))]
    [InlineData(nameof(RuntimeFailedHandoffPreventsAnotherStepOrSave))]
    [InlineData(nameof(RuntimeRequiresMatchingGuardAndAttachedSimulator))]
    [InlineData(nameof(ContinuousMaterialBirthsCannotStarvePaidWater))]
    [InlineData(nameof(RuntimeLayoutReuseKeepsPaidResourceDispatch))]
    [InlineData(nameof(RuntimeScopedReadValidatesBeforePublicationAndPayment))]
    [InlineData(nameof(RuntimePlanningCheckpointRejectsInputsQueuedDuringValidation))]
    public void RuntimeAdvancementContract(string method)
    {
        using var native = new NativeManagedTestContext(); native.LoadMod();
        var assembly = native.LoadFromAssemblyPath(typeof(OwnedWorldAdvancementTests).Assembly.Location);
        assembly.GetType(typeof(OwnedWorldAdvancementTests).FullName!)!
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
    }

    private static void RuntimeHandoffPreservesPendingWaterAndSpentMaterial()
    {
        using var f = new RuntimeFixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        f.Step();
        var spent = f.Save();
        f.AddBuilding(); f.Water.Pending = true;
        f.AfterCapture = () =>
        {
            Assert.Throws<InvalidOperationException>(f.Resources.ThrowIfSaveUnsafe);
            Assert.Throws<InvalidOperationException>(() => f.Resources.TransferInventory(() => { }));
            Assert.Throws<InvalidOperationException>(() => f.Step());
            Assert.Throws<InvalidOperationException>(() => f.Save());
        };
        var admitted = f.Step()!.Value;
        Assert.Equal(2u, admitted.Step.Tick); Assert.Equal(1, f.Water.Commits);
        Assert.Equal(2, f.Session.Simulator.Simulations);
        Assert.Equal(2, PackedCell.Fuel(f.Save().OwnedMaterial!.CaptureSimulation().Cells[5]));
        f.AfterCapture = null;
        var watered = f.Step()!.Value;
        Assert.Equal(3u, watered.Step.Tick); Assert.Equal(1, f.Water.Commits);
        Assert.Equal(3, f.Session.Simulator.Simulations);
        Assert.Equal(3, f.Resources.FieldRevision);
        var saved = f.Save();
        Assert.Equal(5, PackedCell.Fuel(saved.OwnedMaterial!.CaptureSimulation().Cells[3]));
        foreach (var previous in spent.Consequences.BurnDamageStates)
            Assert.Equal(previous, saved.Consequences.BurnDamageStates.Single(row => row.TargetKey == previous.TargetKey));
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(
            saved, snapshot => new(snapshot), (_, _) => f.Current, f.Effects, f.Resources);
        var empty = TimberbornWildfirePersistenceSnapshot.Empty;
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(saved),
            TimberbornWildfirePersistenceCodec.Encode(restored.Capture(empty.AshField, empty.BeaverBehavior)));
    }

    private static void RuntimePlanningFailureRemainsUnpublishedAndRetryable()
    {
        using var f = new RuntimeFixture(); var registry = f.Session.Registry;
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        f.AfterCapture = () => f.Current = Observe(move: true);
        Assert.Throws<ArgumentException>(() => f.Step());
        Assert.Same(registry, f.Session.Registry);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.Equal(0, f.Session.Simulator.Simulations); Assert.False(f.Resources.IsIndeterminate);
        f.AfterCapture = null; Assert.NotNull(f.Step());
    }

    private static void RuntimeDeferredHandoffCannotSpendWaterOrSkipReconciliation()
    {
        using var f = new RuntimeFixture(); f.AddBuilding(); f.Water.Pending = true;
        f.Session.Simulator.MaterialHandoffCapacity = 0;
        Assert.Null(f.Step()); Assert.Equal(0, f.Water.Commits);
        Assert.Equal(0, f.Session.Simulator.Simulations); f.Resources.ThrowIfSaveUnsafe();
        f.Session.Simulator.MaterialHandoffCapacity = Grid.CellCount;
        Assert.NotNull(f.Step()); Assert.Equal(1, f.Water.Commits);
        Assert.Equal(2, PackedCell.Fuel(f.Save().OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.NotNull(f.Step()); Assert.Equal(1, f.Water.Commits);
    }

    private static void RuntimeFailedHandoffPreventsAnotherStepOrSave()
    {
        using var f = new RuntimeFixture(); f.AddBuilding(); f.Water.Pending = true;
        f.Session.Simulator.Accepted = false;
        var error = Assert.Throws<FireSimStepInputException>(() => f.Step());
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, error.Outcome);
        Assert.True(f.Resources.IsIndeterminate); Assert.Equal(0, f.Water.Commits);
        Assert.Throws<InvalidOperationException>(() => f.Save());
        Assert.Throws<InvalidOperationException>(() => f.Step());
    }

    private static void RuntimeRequiresMatchingGuardAndAttachedSimulator()
    {
        using var f = new RuntimeFixture(); int reads = 0;
        TimberbornOwnedLifecycleObservation Capture(FireGrid _, IReadOnlyList<Guid> ids)
        { reads++; return f.ObserveLifecycle(ids); }
        Assert.Throws<InvalidOperationException>(() => f.Session.AdvanceRuntimeNativeWorld(f.Resources, Capture));
        var foreign = new NativeResourceCoordinator();
        foreign.ExcludeSavesDuringDispatch(() => Assert.Throws<InvalidOperationException>(() =>
            f.Session.AdvanceRuntimeNativeWorld(foreign, Capture)));
        f.Resources.Attach(new RetiredDetachmentSimulatorFixture(f.Session.Simulator.CaptureSnapshot()));
        f.Resources.ExcludeSavesDuringDispatch(() => Assert.Throws<InvalidOperationException>(() =>
            f.Session.AdvanceRuntimeNativeWorld(f.Resources, Capture)));
        Assert.Equal(0, reads); Assert.Equal(0, f.Session.Simulator.Simulations);
    }

    private static void ContinuousMaterialBirthsCannotStarvePaidWater()
    {
        using var f = new RuntimeFixture();
        for (int index = 1; index <= 5; index++)
        {
            var id = new Guid(index + 100, 0, 0, new byte[8]);
            f.Native.Live.Clear(); f.Native.Live.UnionWith([A, B, id]);
            f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(id, 5)]);
            f.Water.Pending = true;
            Assert.Equal((uint)index, f.Step()!.Value.Step.Tick);
            Assert.Equal(index, f.Water.Commits);
            Assert.Equal(index, f.Session.Simulator.Simulations);
            f.Resources.ThrowIfSaveUnsafe();
        }
    }

    private sealed class RuntimeFixture : IDisposable
    {
        internal readonly NativeResourceCoordinator Resources = new();
        internal readonly OwnedConsequenceBatchTests.NativeFake Native = new();
        internal readonly PendingRuntimeWater Water;
        internal TimberbornOwnedRestoreObservation Current = Observe();
        internal Action? AfterCapture;
        internal TimberbornOwnedNativeEffects Effects => new(Native, Native, Native, Native, Native);
        internal readonly TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture> Session;
        internal RuntimeFixture(TimberbornInitialMaterialBody[]? bodies = null)
        {
            if (bodies is not null) Current = ObserveBodies(bodies);
            Native.Live.Clear(); Native.Live.UnionWith(bodies is null ? [A, B] : bodies.Select(b => b.EntityId));
            Session = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareInitial(Grid,
                _ => Current.CurrentWorld, capture => TimberbornNativeInitialAccounting.Compose(capture, FireSimParameters.Default, 0),
                snapshot => new(snapshot), Effects, Resources);
            Resources.Attach(Session.Simulator);
            Water = new(() => Assert.Throws<InvalidOperationException>(Resources.ThrowIfSaveUnsafe));
            Resources.Register(Water);
        }
        internal void AddBuilding() { Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]); Native.Live.Add(C); }
        internal TimberbornOwnedLifecycleObservation ObserveLifecycle(IReadOnlyList<Guid> ids) => new(Current,
            ids.Select(id => new KeyValuePair<Guid, TimberbornOwnedBodyPresence>(id, Native.ObservePresence(id))));
        internal TimberbornOwnedStepDelivery? Step(CompletedHomeRepair? repair = null)
        {
            TimberbornOwnedStepDelivery? result = null;
            Resources.ExcludeSavesDuringDispatch(() => result = Session.AdvanceRuntimeNativeWorld(Resources, (_, ids) =>
            { var observed = ObserveLifecycle(ids); AfterCapture?.Invoke(); return observed; }, repair));
            return result;
        }
        internal TimberbornWildfirePersistenceSnapshot Save()
        {
            var empty = TimberbornWildfirePersistenceSnapshot.Empty;
            return Session.Capture(empty.AshField, empty.BeaverBehavior);
        }
        public void Dispose() => Session.Dispose();
    }

    private sealed class PendingRuntimeWater(Action check) : INativeWaterApplicationProducer
    {
        internal bool Pending;
        internal int Commits;
        public bool TryPrepareApplication(out FireSimChange input, out Action commit)
        {
            input = new(3, AddWater: 3);
            commit = () => { check(); Pending = false; Commits++; };
            return Pending;
        }
    }
}
