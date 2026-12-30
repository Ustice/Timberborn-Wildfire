using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MovingBackAfterARetainedStepCannotReuseTheOldLayout(bool saveFirst)
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        f.LifecycleStep();
        var initial = f.Session.Registry;
        var before = f.Save().OwnedMaterial!.CaptureSimulation();
        f.Current = Observe(move: true);
        f.Step();
        var moved = f.Session.Registry;
        Assert.NotSame(initial, moved);
        Assert.Equal(before.TargetIds[3], f.Save().OwnedMaterial!.CaptureSimulation().TargetIds[5]);

        // The observation now matches the old layout, but a different registry is live.
        f.Current = Observe();
        if (saveFirst)
        {
            var pending = f.SaveNative();
            Assert.Equal(A, f.Session.Registry.ResolveCell(3).Owner?.EntityId);
            AssertLifecycleProfile("layout_change=Session ", f.Session.LastLifecycleProfile);
            Assert.Equal(before.TargetIds[3], pending.OwnedMaterial!.CaptureSimulation().TargetIds[5]);
            f.AssertCompleteRestore(pending);
        }

        f.LifecycleStep();
        Assert.Equal(A, f.Session.Registry.ResolveCell(3).Owner?.EntityId);
        AssertLifecycleProfile(saveFirst ? "layout_change=None " : "layout_change=Session ", f.Session.LastLifecycleProfile);
        Assert.NotSame(moved, f.Session.Registry);
        var saved = f.Save();
        var after = saved.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(before.TargetIds[3], after.TargetIds[3]);
        Assert.Equal(0u, after.TargetIds[5]);
        Assert.Equal(5, PackedCell.Fuel(after.Cells[3]));
        f.AssertCompleteRestore(saved);
    }

    [Fact]
    public void StandingTreeDeathRequiresCurrentEvidenceEvenWithUnchangedMaterial()
    {
        using var f = new Fixture();
        f.LifecycleStep();
        var before = f.Save();
        var registry = f.Session.Registry;
        TimberbornOwnedRestoreObservation DeadTree(bool supported)
        {
            var current = ObserveBodies([Tree(A, 3, enabled: false), Tree(B, 4)]);
            return new(current.CurrentWorld, current.RetainedBodies, current.States.Select(state =>
                state.EntityId == A ? new TimberbornRetainedBodyObservation(A, null, true, supported, []) : state));
        }
        f.Current = DeadTree(false);
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(before), TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        f.Current = DeadTree(true);
        f.LifecycleStep();
        Assert.Same(registry, f.Session.Registry);
        Assert.DoesNotContain(A, f.Current.CaptureFreshEligibleOwners([A, B]));
        f.AssertCompleteRestore(f.Save());
    }

    [Fact]
    public void MembershipRebuildSharesOnlyAnUnchangedTerrainAndLiquidBaseline()
    {
        using var f = new Fixture();
        f.LifecycleStep();
        var original = f.Session.Registry;
        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.LifecycleStep();
        Assert.NotSame(original, f.Session.Registry);
        Assert.Same(original.Baseline, f.Session.Registry.Baseline);
        AssertLifecycleProfile("layout_change=Membership ", f.Session.LastLifecycleProfile);
        AssertLifecycleProfile("baseline_reused=True", f.Session.LastLifecycleProfile);

        f.Native.Live.Remove(C);
        var updated = ObserveBodies([Tree(A, 3), Tree(B, 4)]);
        var river = TimberbornInitialEnvironmentCapture.ForOwnedDomain(new(Grid, new(3, 1, 1)), [0, 1, 2],
            [new(3, 0, 0, false, false), new(4, 0, 0, false, false)], [new(2, 0, 1, 2, .1f, .5f, 0)]);
        f.Current = new(updated.CurrentWorld.WithEnvironment(river), updated.RetainedBodies, updated.States);
        f.LifecycleStep();
        AssertLifecycleProfile("layout_change=Membership ", f.Session.LastLifecycleProfile);
        AssertLifecycleProfile("baseline_reused=False", f.Session.LastLifecycleProfile);
        Assert.NotSame(original.Baseline, f.Session.Registry.Baseline);
        Assert.Equal(FireSimBaselineDefinition.Badwater, f.Session.Registry.GetBaselineDefinition(5));
        Assert.Equal(FireSimBaselineDefinition.OpenSoil, original.GetBaselineDefinition(5));
        f.AssertCompleteRestore(f.Save());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LocalStockRefreshRetiresAgainstPublishedRegistryOnly(bool saveFirst)
    {
        using var f = new Fixture([Warehouse(2)]);
        f.LifecycleStep();
        var old = f.Session.Registry;
        var consumer = f.Session.Consumer;
        f.Current = ObserveBodies([Warehouse(1, "Plank")]);
        if (saveFirst) f.SaveNative();
        else Assert.NotNull(f.LifecycleStep());
        Assert.Same(consumer, f.Session.Consumer);
        Assert.NotSame(old, f.Session.Registry);
        Assert.Same(old.CaptureBindings(), f.Session.Registry.CaptureBindings());
        Assert.NotNull(f.Session.Registry.ResolveCell(5).Owner);
        f.Native.Live.Remove(C);
        Assert.True(consumer.RetireNativeOwner(C));
        Assert.Null(f.Session.Registry.ResolveCell(5).Owner);
        Assert.Equal(C, old.ResolveCell(5).Owner!.Value.EntityId);
    }

    [Fact]
    public void RejectedStockRefreshLeavesRetirementBoundToTheLiveRegistry()
    {
        using var f = new Fixture([Warehouse(2)]);
        f.LifecycleStep();
        var old = f.Session.Registry;
        var consumer = f.Session.Consumer;
        f.Current = ObserveBodies([Warehouse(1, "Plank")]);
        f.AfterCapture = () => f.Current = ObserveBodies([Warehouse(2, "Plank")]);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Same(old, f.Session.Registry);
        Assert.Same(consumer, f.Session.Consumer);
        f.Native.Live.Remove(C);
        Assert.True(consumer.RetireNativeOwner(C));
        Assert.Null(old.ResolveCell(5).Owner);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestockingWhileAPineGrowsAddsOnlyTheNewLayer(bool saveBeforeStep)
    {
        var initial = PineAndWarehouse(.2f, "Log");
        using var f = new Fixture(initial);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 2));
        f.Session.Simulator.RegisterChange(new(5, SetFuel: 1));
        f.LifecycleStep();
        var prior = f.Session.Registry;
        var before = f.Save().OwnedMaterial!.CaptureSimulation();
        f.Current = PineAndWarehouse(.7f, "Plank");
        var changes = new MaterialLayoutUpdates();
        Assert.Equal(MaterialLayoutChange.None, initial.CompareLayout(f.Current, changes));
        Assert.Equal((1, 1), (changes.Buildings, changes.Plants));
        // The test simulator uses full reconciliation. Check admission to both
        // compute shortcuts explicitly against the same pair of observations.
        var staged = prior.WithUpdates(changes, f.Current.CurrentWorld.Environment);
        Assert.False(changes.KeepsBuildingSlots(prior, staged, before));
        var growth = TimberbornTreeGrowth.Plan(prior, staged, changes, f.Current, before, f.Session.Simulator);
        Assert.NotNull(growth);
        Assert.Equal(6, Assert.Single(growth.Requests).CellIndex);
        var wrongStock = before.TargetIds.ToArray();
        wrongStock[5] = before.TargetIds[3];
        Assert.Null(TimberbornTreeGrowth.Plan(prior, staged, changes, f.Current,
            before with { TargetIds = wrongStock }, f.Session.Simulator));

        var waiting = saveBeforeStep ? f.SaveNative() : null;
        f.LifecycleStep();
        var saved = f.Save();
        var after = saved.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(before.MaterialAuthority.LastAttemptToken + 1, after.MaterialAuthority.LastAttemptToken);
        Assert.Equal(before.TargetIds[3], after.TargetIds[6]);
        Assert.Equal(before.TargetIds[5], after.TargetIds[5]);
        Assert.NotEqual(after.SlotIds[3], after.SlotIds[6]);
        Assert.Equal(2, PackedCell.Fuel(after.Cells[3]));
        Assert.Equal(1, PackedCell.Fuel(after.Cells[5]));
        Assert.Equal(8, PackedCell.Fuel(after.Cells[6]));
        Assert.Same(prior.CaptureBindings(), f.Session.Registry.CaptureBindings());
        Assert.Contains(Assert.Single(prior.ResolveCell(5).Contributors).Parts, part => part.Key == "stored:Log");
        Assert.Contains(Assert.Single(f.Session.Registry.ResolveCell(5).Contributors).Parts, part => part.Key == "stored:Plank");
        f.AssertCompleteRestore(saved);
        f.LifecycleStep();
        Assert.Equal(after.MaterialAuthority.LastAttemptToken,
            f.Save().OwnedMaterial!.CaptureSimulation().MaterialAuthority.LastAttemptToken);

        if (waiting is null) return;
        Assert.Equal(0u, waiting.OwnedMaterial!.CaptureSimulation().TargetIds[6]);
        using var restored = f.Restore(waiting);
        restored.AdvanceNativeWorld(f.CaptureLifecycle);
        var empty = TimberbornWildfirePersistenceSnapshot.Empty;
        var resumed = restored.Capture(empty.AshField, empty.BeaverBehavior);
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(saved), TimberbornWildfirePersistenceCodec.Encode(resumed));
    }

    private static TimberbornOwnedRestoreObservation PineAndWarehouse(float growth, string good)
    {
        var grid = new FireGrid(3, 1, 3);
        var environment = TimberbornInitialEnvironmentCapture.ForOwnedDomain(new(grid, new(3, 1, 1)), [0, 1, 2],
            [new(3, 0, 0, false, false), new(4, 0, 0, false, false), new(5, 0, 0, false, false)], []);
        var pine = new TimberbornInitialMaterialBody(A, "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), 3), new(new(0, 0, 1), 6)], Tree(A, 3, enabled: false).Yields, [], null,
            isHarvestedTree: false, treeGrowth: growth);
        var store = Warehouse(2, good);
        var world = new TimberbornInitialWorldCapture(grid, [pine, store], [], [], environment,
            new([new(A, []), new(C, [store.Inventories[0].Declaration])]));
        return new(world, (body, roles) => body.EntityId == A
            ? new(roles, null, false, true, growth, false, false, false)
            : new(roles, null, null, false, null, false, false, false));
    }

    [Fact]
    public void ChangedStockAndRiverStageTogetherWithoutReactivatingSpentMaterial()
    {
        using var f = new Fixture([Tree(A, 3), Warehouse(2)]);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        f.LifecycleStep();
        var old = f.Session.Registry;
        var updated = ObserveBodies([Tree(A, 3), Warehouse(1, "Plank")]);
        var river = TimberbornInitialEnvironmentCapture.ForOwnedDomain(new(Grid, new(3, 1, 1)), [0, 1, 2],
            [new(3, 0, 0, false, false), new(5, 0, 0, false, false)], [new(1, 0, 1, 2, .5f, .2f, 0)]);
        f.Current = new(updated.CurrentWorld.WithEnvironment(river), updated.RetainedBodies, updated.States);
        var waiting = f.SaveNative();
        var staged = f.Session.Registry;
        AssertLifecycleProfile("refreshed_buildings=1 refreshed_baseline=True", f.Session.LastLifecycleProfile);
        Assert.Same(old.CaptureBindings(), staged.CaptureBindings());
        Assert.Same(old.ResolveCell(3), staged.ResolveCell(3));
        Assert.Equal(FireSimBaselineDefinition.OpenSoil, old.GetBaselineDefinition(4));
        Assert.Equal(FireSimBaselineDefinition.Badwater, staged.GetBaselineDefinition(4));
        Assert.Equal(old.ResolveCell(5).Owner, staged.ResolveCell(5).Owner);
        Assert.Contains(Assert.Single(old.ResolveCell(5).Contributors).Parts, part => part.Key == "stored:Log");
        Assert.Contains(Assert.Single(staged.ResolveCell(5).Contributors).Parts, part => part.Key == "stored:Plank");
        f.AssertCompleteRestore(waiting);
        f.LifecycleStep();
        var saved = f.Save();
        Assert.Same(staged, f.Session.Registry);
        Assert.Equal(5, PackedCell.Fuel(saved.OwnedMaterial!.CaptureSimulation().Cells[3]));
        f.AssertCompleteRestore(saved);
    }

    [Fact]
    public void LateWarehouseChangeRejectsStagedPartsWithoutPublishingAnyOfThem()
    {
        using var f = new Fixture([Tree(A, 3), Warehouse(2)]);
        f.LifecycleStep();
        var old = f.Session.Registry;
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        f.Current = ObserveBodies([Tree(A, 3), Warehouse(0)]);
        f.AfterCapture = () => f.Current = ObserveBodies([Tree(A, 3), Warehouse(1, "Plank")]);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Same(old, f.Session.Registry);
        Assert.Contains(Assert.Single(old.ResolveCell(5).Contributors).Parts, part => part.Key == "stored:Log");
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        f.AfterCapture = null;
        f.LifecycleStep();
        Assert.Contains(Assert.Single(f.Session.Registry.ResolveCell(5).Contributors).Parts, part => part.Key == "stored:Plank");
    }

    [Fact]
    public void BirthAndStockChangeInSameObservationStillRequireFullMembership()
    {
        using var f = new Fixture([Tree(A, 3), Warehouse(2)]);
        f.LifecycleStep();
        f.Native.Live.Add(B);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Warehouse(0)]);
        f.LifecycleStep();
        AssertLifecycleProfile("layout_change=Membership refreshed_buildings=0", f.Session.LastLifecycleProfile);
        Assert.Equal(B, f.Session.Registry.ResolveCell(4).Owner!.Value.EntityId);
        Assert.False(f.Session.Registry.ResolveCell(5).HasSameEntityStorageComposite);
        f.AssertCompleteRestore(f.Save());
    }
}
