using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedWorldAdvancementTests
{
    private static readonly Guid A = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid B = new("00000000-0000-0000-0000-000000000002");
    private static readonly FireGrid Grid = new(3, 1, 2);

    [Fact]
    public void StepMovesRemainingMaterialAndPreservesCanonicalBodyHistory()
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        Assert.Equal(1u, f.Step()!.Value.Step.Tick);
        var before = f.Save();
        f.Current = Observe(move: true);
        Assert.Equal(2u, f.Step()!.Value.Step.Tick);
        var after = f.Save();
        Assert.Equal(before.Consequences.BurnDamageStates, after.Consequences.BurnDamageStates);
        Assert.Equal(5, PackedCell.Fuel(after.OwnedMaterial!.CaptureSimulation().Cells[5]));
        Assert.Equal(0u, after.OwnedMaterial.CaptureSimulation().TargetIds[3]);
        Assert.Equal(before.OwnedMaterial!.CaptureSimulation().TargetIds[3], after.OwnedMaterial.CaptureSimulation().TargetIds[5]);
        Assert.Equal(1, f.Session.Simulator.Uploads);
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(after,
            snapshot => new(snapshot), (_, _) => f.Current, f.Effects, f.Guard);
        var empty = TimberbornWildfirePersistenceSnapshot.Empty;
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(after),
            TimberbornWildfirePersistenceCodec.Encode(restored.Capture(empty.AshField, empty.BeaverBehavior)));
    }

    [Theory]
    [InlineData("membership")]
    [InlineData("definition")]
    [InlineData("late-movement")]
    public void InvalidNativePreflightLeavesPublishedStateAndGpuUntouched(string mutation)
    {
        using var f = new Fixture();
        var registry = f.Session.Registry; var damage = f.Session.Damage; var consumer = f.Session.Consumer;
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        if (mutation != "late-movement") f.Current = Observe(mutation: mutation);
        else f.AfterCapture = () => f.Current = Observe(move: true);
        Assert.ThrowsAny<ArgumentException>(() => f.Step());
        Assert.Same(registry, f.Session.Registry); Assert.Same(damage, f.Session.Damage); Assert.Same(consumer, f.Session.Consumer);
        Assert.Equal(0, f.Session.Simulator.Simulations); Assert.Equal(0, f.Session.Simulator.Uploads);
        f.AfterCapture = null; f.Current = Observe();
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void UnadmittedMoveDoesNotStepAndCanRetryWithOriginalMaterial()
    {
        using var f = new Fixture(); f.Current = Observe(move: true);
        f.Session.Simulator.MaterialHandoffCapacity = 1;
        Assert.Null(f.Step()); Assert.Equal(0, f.Session.Simulator.Simulations);
        Assert.Equal(0u, f.Session.Simulator.CaptureSnapshot().Tick);
        f.Session.Simulator.MaterialHandoffCapacity = Grid.CellCount;
        Assert.Equal(1u, f.Step()!.Value.Step.Tick);
        Assert.NotEqual(0u, f.Session.Simulator.CaptureSnapshot().TargetIds[5]);
        f.Guard.ThrowIfSaveUnsafe();
    }

    [Fact]
    public void RejectedReceiptPoisonsBeforeConsequenceDelivery()
    {
        using var f = new Fixture(); f.Current = Observe(move: true); f.Session.Simulator.Accepted = false;
        Assert.Throws<InvalidOperationException>(() => f.Step());
        Assert.True(f.Guard.IsIndeterminate); Assert.Empty(f.Native.TreeCalls); Assert.Empty(f.Native.InventoryCalls);
        Assert.Throws<InvalidOperationException>(() => f.Save());
    }

    [Fact]
    public void UploadFailureIsNotAppliedAndReentrantSaveOrStepCannotEscapeTheGuard()
    {
        using var f = new Fixture(); f.Current = Observe(move: true); f.Session.Simulator.FailAt = "Upload";
        f.AfterCapture = () =>
        {
            Assert.Throws<InvalidOperationException>(() => f.Save());
            Assert.Throws<InvalidOperationException>(() => f.Step());
            Assert.Throws<InvalidOperationException>(() => f.Session.Dispose());
        };
        var failure = Assert.Throws<FireSimStepInputException>(() => f.Step());
        Assert.Equal(FireSimStepInputOutcome.NotApplied, failure.Outcome);
        Assert.False(f.Guard.IsIndeterminate); Assert.Equal(0u, f.Session.Simulator.CaptureSnapshot().Tick);
        f.Session.Simulator.FailAt = null;
        Assert.NotNull(f.Step());
    }

    private static TimberbornOwnedRestoreObservation Observe(bool move = false, string? mutation = null)
    {
        TimberbornInitialMaterialBody Body(Guid id, int cell) => new(id, "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), cell)], [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", 2, "Log", mutation == "definition" ? 3 : 2, false, true)], [], null);
        var bodies = mutation == "membership" ? new[] { Body(A, 3) } : new[] { Body(A, move ? 5 : 3), Body(B, 4) };
        var world = new TimberbornInitialWorldCapture(Grid, bodies, [], [],
            TimberbornInitialEnvironmentCapture.ForOwnedDomain(new(Grid, new(3, 1, 1)), [0, 1, 2],
                [new(3, 0, 0, false, false), new(4, 0, 0, false, false), new(5, 0, 0, false, false)], []),
            new(bodies.Select(body => new TimberbornBodyInventoryDeclarations(body.EntityId, []))));
        return new(world, bodies, bodies.Select(body => new TimberbornRetainedBodyObservation(body.EntityId, null, false, true, [])));
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativeResourceTransaction Guard = new();
        internal readonly OwnedConsequenceBatchTests.NativeFake Native = new();
        internal TimberbornOwnedRestoreObservation Current = Observe();
        internal Action? AfterCapture;
        internal TimberbornOwnedNativeEffects Effects => new(Native, Native, Native, Native, Native);
        internal readonly TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture> Session;
        internal Fixture() => Session = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareInitial(Grid,
            _ => Current.CurrentWorld, capture => TimberbornNativeInitialAccounting.Compose(capture, FireSimParameters.Default, 0),
            snapshot => new(snapshot), Effects, Guard);
        internal TimberbornOwnedStepDelivery? Step() => Session.AdvanceRetainedWorld((_, _) =>
        { var observed = Current; AfterCapture?.Invoke(); return observed; });
        internal TimberbornWildfirePersistenceSnapshot Save()
        {
            var empty = TimberbornWildfirePersistenceSnapshot.Empty;
            return Session.Capture(empty.AshField, empty.BeaverBehavior);
        }
        public void Dispose() => Session.Dispose();
    }
}
