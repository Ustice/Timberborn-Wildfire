using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static void AssertLifecycleProfile(string expected, string profile)
    {
        if (TimberbornStepLog.Enabled) Assert.Contains(expected, profile);
        else Assert.Equal("planning=unmeasured", profile);
    }

    [Fact]
    public void OnlyFinishedPlansPublishLifecycleTimings()
    {
        using var f = new Fixture();
        f.LifecycleStep();
        var first = f.Session.LastLifecycleProfile;
        f.AfterCapture = () => throw new IOException("native read failed");
        Assert.Throws<IOException>(() => f.LifecycleStep());
        Assert.Equal(first, f.Session.LastLifecycleProfile);

        f.AfterCapture = null;
        Assert.Equal(2u, f.LifecycleStep()!.Value.Step.Tick);
        var profile = f.Session.LastLifecycleProfile;
        if (!TimberbornStepLog.Enabled)
        {
            Assert.Equal("planning=unmeasured", profile);
            return;
        }

        var fields = profile.Split(' ').Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => pair[1]);
        Assert.Equal("None", fields["layout_change"]);
        double Time(string key) => double.Parse(fields[key + "_ms"], System.Globalization.CultureInfo.InvariantCulture);
        double parts = Time("gpu_snapshot") + Time("history") + Time("bindings") + Time("association");
        Assert.InRange(Math.Abs(Time("snapshot") - parts), 0, .003); // Five rounded millisecond values.
        foreach (string key in new[] { "capture", "membership", "plan", "reread", "verify" })
            Assert.True(Time(key) >= 0);
    }

    [Fact]
    public void RetainedMaterialStillNeedsLiveSupportAfterDeathEvenIfTheWorldIsShared()
    {
        var initial = ObserveBodies([Tree(A, 3)]).CurrentWorld;
        var next = initial.WithEnvironment(initial.Environment);
        Assert.True(initial.SharesBodyCapture(next));
        Assert.False(initial.SharesBodyCapture(ObserveBodies([Tree(A, 3)]).CurrentWorld));
        static TimberbornOwnedRestoreObservation Read(TimberbornInitialWorldCapture world, float growth, bool dead) =>
            new(world, (_, roles) => new(roles, null, dead, !dead, growth, false, false, false));
        var previous = Read(initial, .8f, false);
        previous.RequireSupportedCurrentWorld();
        var grown = Read(next, .9f, false);
        Assert.Equal(MaterialLayoutChange.None, previous.CompareLayout(grown, new()));
        Assert.False(previous.SameReadings(grown));
        grown.RequireSupportedCurrentWorld();
        var unsupported = Read(next, .9f, true);
        Assert.Equal(MaterialLayoutChange.None, grown.CompareLayout(unsupported, new()));
        Assert.Throws<NotSupportedException>(unsupported.RequireSupportedCurrentWorld);
        Assert.Throws<NotSupportedException>(unsupported.RequireSupportedCurrentWorld);
    }

    [Fact]
    public void OnlyVerifiedLiveIdsCanSkipTheSecondRegistryLookup()
    {
        var world = ObserveBodies([Tree(A, 3), Tree(C, 4)], excluded:
            [new(B, "Pine", TimberbornInitialCaptureExclusion.PendingConstruction)]);
        var retired = new Guid("00000000-0000-0000-0000-000000000004");
        var queried = new List<Guid>();
        var reader = new TimberbornOwnedLifecycleObservation.VerifiedPresence();
        var reading = reader.Capture(world, [A, B, retired], id =>
        {
            queried.Add(id);
            return id == B ? TimberbornOwnedBodyPresence.Uninitialized : TimberbornOwnedBodyPresence.Absent;
        });
        Assert.Equal([B, retired], queried);
        Assert.Equal(TimberbornOwnedBodyPresence.Live, reading.PresenceAt(0, A));
        Assert.Equal(TimberbornOwnedBodyPresence.Uninitialized, reading.PresenceAt(1, B));
        Assert.Equal(TimberbornOwnedBodyPresence.Absent, reading.PresenceAt(2, retired));
        Assert.Throws<ArgumentException>(() => reading.PresenceAt(2, C));

        var repeated = reader.Capture(world, [A, B, retired], id =>
            id == B ? TimberbornOwnedBodyPresence.Uninitialized : TimberbornOwnedBodyPresence.Absent);
        Assert.True(repeated.SameReadings(reading));
        var changed = reader.Capture(world, [A, B, retired], _ => TimberbornOwnedBodyPresence.Absent);
        Assert.False(changed.SameReadings(reading));
        Assert.Equal(TimberbornOwnedBodyPresence.Uninitialized, repeated.PresenceAt(1, B));
        Assert.Throws<ArgumentException>(() => reader.Capture(world, [A, A, C], _ => TimberbornOwnedBodyPresence.Live));
        var replaced = reader.Capture(world, [A, C, retired], _ => TimberbornOwnedBodyPresence.Absent);
        Assert.Equal(TimberbornOwnedBodyPresence.Live, replaced.PresenceAt(1, C));
        Assert.Equal(TimberbornOwnedBodyPresence.Absent, changed.PresenceAt(1, B));
    }

    [Fact]
    public void NativeOwnerAlignmentRequiresExactMembershipAndKeepsPrivateCanonicalOrder()
    {
        var world = ObserveBodies([Tree(A, 3), Tree(B, 4)]).CurrentWorld;
        var declarations = world.InventoryDeclarations!;
        var reversed = world.Bodies.Reverse().ToArray();
        Assert.True(declarations.RequireOwners(world.Bodies));
        Assert.False(declarations.RequireOwners(reversed));
        Assert.Throws<ArgumentException>(() => declarations.RequireOwners([reversed[0], reversed[0]]));
        Assert.Throws<ArgumentException>(() => declarations.RequireOwners([Tree(A, 3), Tree(C, 4)]));
        Assert.Throws<ArgumentException>(() => new TimberbornInitialWorldCapture(Grid, reversed,
            [new(A, "Pine", TimberbornInitialCaptureExclusion.PendingConstruction)], [], world.Environment));

        var copy = new TimberbornInitialWorldCapture(Grid, reversed, [], [], world.Environment, declarations);
        reversed[0] = Tree(C, 5);
        Assert.Equal(world.Bodies, copy.Bodies);
    }

    [Fact]
    public void PresenceRemainsIndependentAndRequiresExactIdsInBothDirections()
    {
        using var f = new Fixture();
        var history = f.Save().OwnedMaterial!.History!;
        var source = new KeyValuePair<Guid, TimberbornOwnedBodyPresence>[]
        {
            new(B, TimberbornOwnedBodyPresence.Live), new(A, TimberbornOwnedBodyPresence.Live)
        };
        var observed = new TimberbornOwnedLifecycleObservation(f.Current, source);
        var capture = TimberbornOwnedLifecycleObservation.Capture(f.Current, [A, B], f.Native.ObservePresence);
        Assert.Equal(B, source[0].Key);
        source[0] = source[1];
        Assert.True(observed.SameReadings(capture));
        observed.RequireSameMembership(history);
        Assert.False(observed.FindMembershipChanges(history).Changed);
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedLifecycleObservation(f.Current, source));
        Assert.Throws<ArgumentException>(() =>
            TimberbornOwnedLifecycleObservation.Capture(f.Current, [B, A, B], f.Native.ObservePresence));
        var replaced = TimberbornOwnedLifecycleObservation.Capture(f.Current, [A, C], f.Native.ObservePresence);
        Assert.False(observed.SameReadings(replaced));
        Assert.Throws<ArgumentException>(() => replaced.FindMembershipChanges(history));
    }

    [Fact]
    public void MembershipChecksArrivalsOnBothSidesOfRetainedBodies()
    {
        using var f = new Fixture([Tree(B, 4)]);
        var saved = f.Save();
        var history = saved.OwnedMaterial!.History!;
        f.Native.Live.UnionWith([A, C]);
        f.Current = ObserveBodies([Warehouse(7), Tree(B, 4), Tree(A, 3, enabled: false)]);
        Assert.Throws<NotSupportedException>(() => TimberbornOwnedMembershipPlan.Build(history,
            saved.Consequences, f.CaptureLifecycle(Grid, [B])));

        f.Current = ObserveBodies([Warehouse(7), Tree(B, 4, enabled: false), Tree(A, 3)]);
        var current = f.CaptureLifecycle(Grid, [B]);
        Assert.Throws<NotSupportedException>(() => current.RequireSameMembership(history));
        Assert.Equal([0, 2], current.FindMembershipChanges(history).Arrivals);
        var plan = TimberbornOwnedMembershipPlan.Build(history, saved.Consequences, current);
        Assert.True(current.Current.CanActivate(A));
        Assert.False(current.Current.CanActivate(B));
        Assert.True(current.Current.CanActivate(C));
        Assert.Equal([A, B, C], plan.History.Owners.Select(owner => owner.EntityId));
    }

    [Fact]
    public void MembershipCarriesDamageByIdentityAcrossInterleavedRetirementsAndArrivals()
    {
        var d = new Guid("00000000-0000-0000-0000-000000000004");
        using var f = new Fixture([Tree(A, 3), Tree(B, 4), Tree(d, 5)]);
        var saved = f.Save();
        var history = saved.OwnedMaterial!.History!;
        var rows = saved.Consequences.BurnDamageStates.ToDictionary(row => row.TargetKey);
        string Key(Guid id) => history.Owners.Single(o => o.EntityId == id).TargetKey.StableId;
        var damaged = rows[Key(d)] with { DamageTaken = 1, LastDamagedTick = 7 };
        f.Native.Live.Remove(B);
        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(C, 4), Tree(d, 5)]);
        var current = f.CaptureLifecycle(Grid, [A, B, d]);
        var plan = TimberbornOwnedMembershipPlan.Build(history, new([damaged, rows[Key(B)], rows[Key(A)]]), current);
        var next = plan.Consequences.BurnDamageStates.ToDictionary(row => row.TargetKey);
        Assert.Equal(3, next.Count);
        Assert.Equal(damaged, next[Key(d)]);
        Assert.Equal(rows[Key(A)], next[Key(A)]);
        Assert.False(next.ContainsKey(Key(B)));
        var fresh = next[plan.History.Owners.Single(o => o.EntityId == C).TargetKey.StableId];
        Assert.Equal(0, fresh.DamageTaken);
        var ordered = TimberbornOwnedMembershipPlan.Build(history, new([rows[Key(A)], rows[Key(B)], damaged]), current);
        Assert.Equal([rows[Key(A)], fresh, damaged], ordered.Consequences.BurnDamageStates);
        var partial = TimberbornOwnedMembershipPlan.Build(history, new([rows[Key(A)], damaged, rows[Key(B)]]), current);
        Assert.Equal(next.OrderBy(pair => pair.Key),
            partial.Consequences.BurnDamageStates.ToDictionary(row => row.TargetKey).OrderBy(pair => pair.Key));
        Assert.Throws<ArgumentException>(() => TimberbornOwnedMembershipPlan.Build(history,
            new([damaged, rows[Key(A)]]), current));
    }

    [Fact]
    public void MembershipKeepsOriginalHistoryOnlyForTheSameIdentities()
    {
        using var f = new Fixture();
        var saved = f.Save();
        var history = saved.OwnedMaterial!.History!;
        TimberbornOwnedMembershipPlan Plan() => TimberbornOwnedMembershipPlan.Build(history, saved.Consequences,
            f.CaptureLifecycle(Grid, [A, B]));
        f.Current = ObserveBodies([Tree(A, 3, enabled: false), Tree(B, 4)]);
        var original = f.Current;
        var unchanged = Plan();
        Assert.Same(history, unchanged.History);
        Assert.Same(saved.Consequences, unchanged.Consequences);

        f.Current = ObserveBodies([Tree(A, 3), Warehouse(7)]);
        Assert.Throws<NotSupportedException>(() => Plan());
        f.Native.Live.Remove(B);
        f.Native.Live.Add(C);
        var replaced = Plan();
        Assert.NotSame(history, replaced.History);
        Assert.Equal([B], new[] { A, B, C }.Where(original.CanActivate));
        Assert.Equal([A, C], new[] { A, B, C }.Where(f.Current.CanActivate));
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, replaced.History.Owners.Single(o => o.EntityId == B).Retention);
        Assert.Equal(OwnedBodyRetention.RetainedBody, replaced.History.Owners.Single(o => o.EntityId == C).Retention);
    }

    [Fact]
    public void RefreshCopiesOnlyChangedReadingsAndAgreesWithAnIndependentCapture()
    {
        var original = ObserveBodies([Warehouse(7), Tree(B, 4), Tree(A, 3)]).CurrentWorld;
        var changed = ObserveBodies([Tree(A, 3, enabled: false), Tree(B, 4), Warehouse(3, "Plank")]).CurrentWorld;
        var roles = changed.InventoryDeclarations!.Bodies;
        var refreshed = original.RefreshBodies([new(0, changed.Bodies[0], roles[0]), new(2, changed.Bodies[2], roles[2])]);
        Assert.NotNull(refreshed);
        Assert.True(refreshed.SameReadings(changed));
        var next = refreshed.WithEnvironment(original.Environment);
        Assert.Same(refreshed.Bodies, next.Bodies);
        Assert.NotSame(original.Bodies, next.Bodies);
        foreach (var world in new[] { original, refreshed, next })
        {
            var count = 0;
            _ = new TimberbornOwnedRestoreObservation(world, (slot, body, declarations) =>
            {
                Assert.Equal(count++, slot);
                Assert.Same(world.Bodies[slot], body);
                Assert.Same(world.InventoryDeclarations!.Bodies[slot], declarations);
                return new(declarations, null, null, false, null, false, false, false);
            });
            Assert.Equal(world.Bodies.Count, count);
        }
        Assert.Same(original.Bodies[1], refreshed.Bodies[1]);
        Assert.True(original.SameReadings(ObserveBodies([Tree(A, 3), Tree(B, 4), Warehouse(7)]).CurrentWorld));
        Assert.False(original.SameReadings(refreshed));
    }

    [Fact]
    public void RefreshRejectsLayoutChangesAndAmbiguousOwnerOrRoleEvidence()
    {
        var world = ObserveBodies([Tree(A, 3), Tree(B, 4), Warehouse(3)]).CurrentWorld;
        var roles = world.InventoryDeclarations!.Bodies;
        Assert.Null(world.RefreshBodies([new(0, Tree(A, 4), roles[0])]));
        Assert.Null(world.RefreshBodies([new(0, Tree(B, 3), roles[0])]));
        Assert.Null(world.RefreshBodies([new(2, Warehouse(2), new(C, []))]));
        Assert.Null(world.RefreshBodies([new(2, Warehouse(2), roles[0])]));
        Assert.Null(world.RefreshBodies([new(2, Warehouse(2, enabled: false), roles[2])]));
        Assert.Null(world.RefreshBodies([new(2, Warehouse(2), roles[2]), new(2, Warehouse(1), roles[2])]));
        Assert.Null(world.RefreshBodies([new(-1, Warehouse(2), roles[2])]));
        Assert.Null(world.RefreshBodies([new(3, Warehouse(2), roles[2])]));
    }

    [Fact]
    public void DisabledYieldIsReportedSeparatelyFromAChangeInAvailableStock()
    {
        var tree = Tree(A, 3);
        var disabled = Tree(A, 3, enabled: false);
        TimberbornInitialMaterialBody WithYield(int actual, int declared) => new(A, "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), 3)], [new(TimberbornCapturedYieldRole.Cuttable, "Cuttable", "Log", actual, "Log", declared, false, true)], [], null);

        Assert.Equal(MaterialLayoutChange.YieldAvailability, tree.CompareLayout(disabled, exactStock: true));
        Assert.Equal(MaterialLayoutChange.YieldAmount, tree.CompareLayout(WithYield(1, 2), exactStock: true));
        Assert.Equal(MaterialLayoutChange.Yield, tree.CompareLayout(WithYield(2, 3), exactStock: false));
        Assert.Equal(MaterialLayoutChange.None, tree.CompareLayout(disabled, exactStock: false));
        Assert.Equal(MaterialLayoutChange.None, tree.CompareLayout(WithYield(1, 2), exactStock: false));
        Assert.Equal(MaterialLayoutChange.Yield, tree.CompareLayout(WithYield(1, 3), exactStock: false));
        Assert.False(tree.SameReadings(disabled));
        Assert.False(tree.SameReadings(WithYield(1, 2)));
    }

    [Fact]
    public void YieldCycleKeepsTheSameTreeAndItsSpentFuelButRejectsAMidStepChange()
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        f.LifecycleStep();
        var registry = f.Session.Registry;
        var mature = f.Current;
        f.Current = ObserveBodies([Tree(A, 3, enabled: false), Tree(B, 4)]);
        f.LifecycleStep();
        Assert.Same(registry, f.Session.Registry);
        var saved = f.Save();
        f.AssertCompleteRestore(saved);
        f.AfterCapture = () => f.Current = mature;
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(saved), TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        f.AfterCapture = null;
        f.LifecycleStep();
        Assert.Same(registry, f.Session.Registry);
        Assert.Equal(5, PackedCell.Fuel(f.Save().OwnedMaterial!.CaptureSimulation().Cells[3]));
        f.AssertCompleteRestore(f.Save());
    }

    [Fact]
    public void UnchangedLayoutReusesCanonicalServicesButPreservesEachStepsMaterialAndDamage()
    {
        using var f = new Fixture();
        var loaded = f.Session.Registry;
        var history = f.Guard.CaptureAtRest(f.Session.Consumer.CopyHistoryForLifecycleDuringCapture);
        Assert.True(f.Session.Damage.HasRestoredAccounting(history.Owners));
        f.LifecycleStep();
        Assert.Same(loaded, f.Session.Registry);
        AssertLifecycleProfile("layout_change=None ", f.Session.LastLifecycleProfile);
        var registry = f.Session.Registry; var consumer = f.Session.Consumer;
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4)], new Dictionary<Guid, float> { [A] = .5f });
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        Assert.Equal(2u, f.LifecycleStep()!.Value.Step.Tick);
        AssertLifecycleProfile("history_reused=True ", f.Session.LastLifecycleProfile);
        AssertLifecycleProfile("layout_change=None ", f.Session.LastLifecycleProfile);
        Assert.Same(registry, f.Session.Registry); Assert.Same(consumer, f.Session.Consumer);
        var saved = f.Save();
        Assert.Equal(5, PackedCell.Fuel(saved.OwnedMaterial!.CaptureSimulation().Cells[3]));
        Assert.Contains(saved.Consequences.BurnDamageStates, state => state.DamageTaken > 0);
        f.AssertCompleteRestore(saved);
        f.Native.Live.Add(C); f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.LifecycleStep(); Assert.NotSame(registry, f.Session.Registry);
        AssertLifecycleProfile("layout_change=Membership ", f.Session.LastLifecycleProfile);
        Assert.Equal(2, PackedCell.Fuel(f.Save().OwnedMaterial!.CaptureSimulation().Cells[5]));
    }

    [Fact]
    public void FirstObservationAfterBirthRequiresLiveProofWithoutRebuildingAgain()
    {
        using var f = new Fixture();
        f.LifecycleStep();
        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.LifecycleStep();
        var registry = f.Session.Registry;
        var consumer = f.Session.Consumer;

        // The new owner is now historical. Missing evidence must still block reuse.
        f.Native.Live.Remove(C);
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        f.Native.Live.Add(C);
        Assert.Equal(3u, f.LifecycleStep()!.Value.Step.Tick);
        Assert.Same(registry, f.Session.Registry);
        Assert.Same(consumer, f.Session.Consumer);
        f.AssertCompleteRestore(f.Save());
    }

    [Fact]
    public void RetiredOwnerBetweenTwoNewBodiesStillRequiresAbsenceOnReuse()
    {
        using var f = new Fixture([Tree(B, 4), Tree(C, 5)]);
        f.LifecycleStep();
        var last = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        f.Native.Live.Remove(B);
        f.Native.Live.UnionWith([A, last]);
        f.Current = ObserveBodies([Tree(last, 4), Tree(A, 3), Tree(C, 5)]);
        f.LifecycleStep();
        var registry = f.Session.Registry;

        f.Native.Live.Add(B);
        Assert.Throws<NotSupportedException>(() => f.LifecycleStep());
        f.Native.Live.Remove(B);
        Assert.Equal(3u, f.LifecycleStep()!.Value.Step.Tick);
        Assert.Same(registry, f.Session.Registry);
        f.AssertCompleteRestore(f.Save());
    }

    [Fact]
    public void SubstitutingAHistoricalIdentityCannotPassTheCountCheck()
    {
        using var f = new Fixture();
        f.LifecycleStep();
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        Assert.Throws<ArgumentException>(() => f.Session.AdvanceNativeWorld((_, ids) =>
            new TimberbornOwnedLifecycleObservation(f.Current, ids.Select(id =>
                new KeyValuePair<Guid, TimberbornOwnedBodyPresence>(id == B ? C : id, TimberbornOwnedBodyPresence.Live)))));
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
    }

    [Fact]
    public void ReusedLayoutReplansDeferredHandoffAfterSavingWithoutRefillingSpentArchive()
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5)); f.LifecycleStep();
        f.Native.Live.Add(C); f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 3)]);
        f.Session.Simulator.MaterialHandoffCapacity = 0;
        Assert.Null(f.LifecycleStep());
        var admitted = f.Session.Registry;
        var waiting = f.SaveNative();
        Assert.Same(admitted, f.Session.Registry);
        Assert.Equal(1u, waiting.OwnedMaterial!.CaptureSimulation().Tick);
        // The first observation after birth includes the newly historical identity too.
        // Once that membership is settled, repeated saves and dispatch reuse the layout.
        var registry = f.Session.Registry;
        f.SaveNative(); Assert.Same(registry, f.Session.Registry); f.AssertCompleteRestore(waiting);
        f.Session.Simulator.MaterialHandoffCapacity = Grid.CellCount;
        Assert.Equal(2u, f.LifecycleStep()!.Value.Step.Tick);
        Assert.Same(registry, f.Session.Registry);
        Assert.Equal(5, PackedCell.Fuel((ushort)Assert.Single(f.Save().OwnedMaterial!.CaptureSimulation().MaterialAuthority.Archives).PackedCell));
    }

    [Fact]
    public void RestoredLayoutStillReconcilesPendingMovementBeforeTheFirstStep()
    {
        using var f = new Fixture();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 5));
        f.LifecycleStep();
        var saved = f.Save();
        f.Current = Observe(move: true);
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(saved,
            snapshot => new(snapshot), (_, _) => f.Current, f.Effects, f.Guard);
        var registry = restored.Registry;
        restored.Simulator.MaterialHandoffCapacity = 0;
        Assert.Null(restored.AdvanceNativeWorld(f.CaptureLifecycle));
        Assert.Equal(0, restored.Simulator.Simulations);
        restored.Simulator.MaterialHandoffCapacity = Grid.CellCount;
        Assert.Equal(2u, restored.AdvanceNativeWorld(f.CaptureLifecycle)!.Value.Step.Tick);
        Assert.Same(registry, restored.Registry);
        Assert.Equal(1, restored.Simulator.Uploads);
        var result = restored.Simulator.CaptureSnapshot();
        Assert.Equal(5, PackedCell.Fuel(result.Cells[5]));
        Assert.Equal(0u, result.TargetIds[3]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReusedLayoutStillRejectsLateNativeMovementBeforeAnyDispatchOrPublication(bool advanced)
    {
        using var f = new Fixture();
        if (advanced) f.LifecycleStep();
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save()); var registry = f.Session.Registry;
        f.AfterCapture = () => f.Current = Observe(move: true);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Same(registry, f.Session.Registry); Assert.Equal(advanced ? 1 : 0, f.Session.Simulator.Simulations);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        f.AfterCapture = null; f.LifecycleStep();
        Assert.NotSame(registry, f.Session.Registry);
        Assert.NotEqual(0u, f.Save().OwnedMaterial!.CaptureSimulation().TargetIds[5]);
    }

    private static TimberbornInitialMaterialBody Warehouse(int amount, string good = "Log", bool enabled = true) =>
        new(C, "SmallWarehouse.IronTeeth", TimberbornInitialBodyShape.Stockpile, [new(new(0, 0, 0), 5)], [],
            [new(new(TimberbornNativeInventoryRole.Stockpile, "Stockpile"), enabled, [new(good, amount)])], [new("Log", 3)]);

    [Fact]
    public void DeliveryKeepsTheCompiledDefinitionThroughReplantingButNeverCopiesStock()
    {
        var warehouse = Warehouse(2);
        var registry = new TimberbornNativeMaterialRegistry(Grid, []);
        registry.Reconcile([warehouse.Material, Tree(A, 3).Material], []);
        var delivered = Warehouse(25);
        delivered.ReuseStockMaterial(warehouse);
        Assert.Same(warehouse.Material, delivered.Material);
        Assert.False(delivered.SameReadings(warehouse));
        Assert.Equal(25, delivered.Inventories.Single().Stock.Single().Amount);
        var next = registry.Rebuild(registry.Baseline, [delivered.Material, Tree(B, 3).Material]);
        Assert.Same(registry.ResolveCell(5), next.ResolveCell(5));
        Assert.Equal(B, next.ResolveCell(3).Owner!.Value.EntityId);

        foreach (var changed in new[] { Warehouse(0), Warehouse(25, "Plank"), Warehouse(25, enabled: false) })
        {
            changed.ReuseStockMaterial(delivered);
            Assert.NotSame(delivered.Material, changed.Material);
        }
    }

    [Theory]
    [InlineData(1, "Log", true, true)]
    [InlineData(25, "Log", true, true)]
    [InlineData(0, "Log", true, false)]
    [InlineData(2, "Plank", true, false)]
    [InlineData(2, "Log", false, false)]
    public void BuildingStockReusesLayoutOnlyWhileTheSameGoodsRemain(int amount, string good, bool enabled, bool reuse)
    {
        using var f = new Fixture([Tree(A, 3), Tree(B, 4), Warehouse(2)]);
        f.LifecycleStep();
        var registry = f.Session.Registry;
        var previous = f.Current;
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Warehouse(amount, good, enabled)]);
        Assert.False(previous.SameReadings(f.Current));
        f.LifecycleStep();
        Assert.Equal(reuse, ReferenceEquals(registry, f.Session.Registry));
        bool refreshed = !reuse && enabled;
        AssertLifecycleProfile(enabled ? "layout_change=None " : "layout_change=Inventory ", f.Session.LastLifecycleProfile);
        AssertLifecycleProfile($"refreshed_buildings={(refreshed ? 1 : 0)} ", f.Session.LastLifecycleProfile);
        if (refreshed)
        {
            Assert.Same(registry.CaptureBindings(), f.Session.Registry.CaptureBindings());
            Assert.Same(registry.ResolveCell(3), f.Session.Registry.ResolveCell(3));
            Assert.NotSame(registry.ResolveCell(5), f.Session.Registry.ResolveCell(5));
        }
        f.AssertCompleteRestore(f.Save());
    }

    [Fact]
    public void LateQuantityChangeStillRejectsBeforeDispatchEvenWhenLayoutWouldMatch()
    {
        using var f = new Fixture([Tree(A, 3), Tree(B, 4), Warehouse(2)]);
        f.LifecycleStep();
        var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        f.AfterCapture = () => f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Warehouse(1)]);
        Assert.Throws<ArgumentException>(() => f.LifecycleStep());
        Assert.Equal(1, f.Session.Simulator.Simulations);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
    }

    private static void RuntimeLayoutReuseKeepsPaidResourceDispatch()
    {
        using var f = new RuntimeFixture(); f.Step();
        var registry = f.Session.Registry; var consumer = f.Session.Consumer;
        f.Water.Pending = true;
        Assert.Equal(2u, f.Step()!.Value.Step.Tick);
        Assert.Same(registry, f.Session.Registry); Assert.Same(consumer, f.Session.Consumer);
        Assert.Equal(1, f.Water.Commits);
        Assert.Contains(f.Session.Simulator.AppliedChanges, input => input.CellIndex == 3 && input.AddWater == 3);
        Assert.Equal(2u, f.Save().OwnedMaterial!.CaptureSimulation().Tick);
    }

    private static void RuntimeScopedReadValidatesBeforePublicationAndPayment()
    {
        using var f = new RuntimeFixture(); f.Step();
        var registry = f.Session.Registry; var before = TimberbornWildfirePersistenceCodec.Encode(f.Save());
        f.Water.Pending = true; int validations = 0; bool fail = true;
        void Step() => f.Resources.ExcludeSavesDuringDispatch(() => f.Session.AdvanceRuntimeNativeWorld(f.Resources,
            (_, ids, _) => new TimberbornOwnedLifecycleRead(f.ObserveLifecycle(ids), () =>
            {
                validations++;
                Assert.Throws<InvalidOperationException>(() => f.Save());
                Assert.Throws<InvalidOperationException>(() => f.Resources.TransferInventory(() => { }));
                if (fail) throw new InvalidOperationException("Native world changed after capture.");
            })));
        Assert.Throws<InvalidOperationException>(Step);
        Assert.Equal(1, validations); Assert.Equal(0, f.Water.Commits); Assert.Equal(1, f.Session.Simulator.Simulations);
        Assert.Same(registry, f.Session.Registry); Assert.False(f.Resources.IsIndeterminate);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.Save()));
        fail = false; Step();
        Assert.Equal(2, validations); Assert.Equal(1, f.Water.Commits); Assert.Equal(2, f.Session.Simulator.Simulations);
    }

    private static void RuntimePlanningCheckpointRejectsInputsQueuedDuringValidation()
    {
        using var f = new RuntimeFixture(); f.Step(); f.Water.Pending = true;
        var registry = f.Session.Registry;
        Assert.Throws<ArgumentException>(() => f.Resources.ExcludeSavesDuringDispatch(() =>
            f.Session.AdvanceRuntimeNativeWorld(f.Resources, (_, ids, _) => new TimberbornOwnedLifecycleRead(f.ObserveLifecycle(ids),
                () => f.Session.Simulator.RegisterChange(new(3, SetHeat: 4))))));
        Assert.Same(registry, f.Session.Registry); Assert.Equal(0, f.Water.Commits); Assert.Equal(1, f.Session.Simulator.Simulations);
        Assert.False(f.Resources.IsIndeterminate);
        Assert.Equal((byte?)4, Assert.Single(f.Save().OwnedMaterial!.CaptureSimulation().PendingChanges).SetHeat);
        Assert.Equal(2u, f.Step()!.Value.Step.Tick); Assert.Equal(1, f.Water.Commits);
    }
}

public sealed class OwnedMaterialBaselineReuseTests
{
    [Theory]
    [InlineData(.1f, .9f, 0, 0, true)]
    [InlineData(.1f, 1f, 0, 0, true)]
    [InlineData(.1f, 1.01f, 0, 0, false)]
    [InlineData(0, float.Epsilon, 0, 0, false)]
    [InlineData(.1f, .2f, .1f, .9f, true)]
    [InlineData(.1f, .1f, 0, .1f, false)]
    public void OnlyEqualLiquidMaterialVoxelsCanReuseTheBaseline(float beforeDepth, float afterDepth,
        float beforeContamination, float afterContamination, bool same)
    {
        var grid = new FireGrid(1, 1, 4);
        TimberbornInitialEnvironmentCapture Capture(float depth, float contamination) => new(grid, [], [],
            [new(0, 0, 1, 4, depth, contamination, 0)]);
        var before = Capture(beforeDepth, beforeContamination); var after = Capture(afterDepth, afterContamination);
        Assert.Equal(same, before.SameMaterialBaseline(after));
        var refreshed = before.RefreshFields([], after.WaterColumns);
        Assert.Equal(same, before.SameMaterialBaseline(refreshed));
        Assert.Equal(same, refreshed.SameMaterialBaseline(before));
        Assert.True(after.SameReadings(refreshed));
        // A second refresh matches its parent, even if that parent no
        // longer matches the original layer count or contamination.
        var next = refreshed.RefreshFields([], refreshed.WaterColumns);
        Assert.True(next.SameMaterialBaseline(refreshed));
        Assert.Equal(same, next.SameMaterialBaseline(before));
        Assert.Equal(same, before.SameMaterialBaseline(next));
        if (same)
        {
            var a = TimberbornInitialEnvironmentProjection.Project(before).MaterialBaseline;
            var b = TimberbornInitialEnvironmentProjection.Project(after).MaterialBaseline;
            for (int cell = 0; cell < grid.CellCount; cell++) Assert.Equal(a.GetCell(cell), b.GetCell(cell));
        }
    }

    [Fact]
    public void TidesOnOpenSoilStillChangeFloodContactWithoutChangingMaterial()
    {
        var grid = new FireGrid(1, 1, 4);
        var dry = new TimberbornInitialEnvironmentCapture(grid, [0], [new(1, 0, 0, false, false)], []);
        var wet = dry.RefreshFields(dry.SoilSurfaces, [new(0, 0, 1, 4, float.Epsilon, .8f, 0)]);
        var deep = dry.RefreshFields(dry.SoilSurfaces, [new(0, 0, 1, 4, 1.01f, .8f, 0)]);
        Assert.False(dry.SameReadings(wet));
        Assert.True(dry.SameMaterialBaseline(wet));
        Assert.True(wet.SameMaterialBaseline(dry));
        Assert.False(wet.SameMaterialBaseline(deep));
        var projection = TimberbornInitialEnvironmentProjection.Project(wet);
        Assert.Equal(.8f, Assert.Single(projection.LiquidContacts).Contamination);
        Assert.Equal(FireSimBaselineDefinition.OpenSoil, projection.MaterialBaseline.GetCell(1));
        Assert.Equal(0, projection.InitialFields[1].Wetness);
    }

    [Fact]
    public void MixedLiquidComparisonsAgreeWithIndependentBaselineProjection()
    {
        // Vary a shallow film, an exposed liquid column and a second layer above a ledge.
        var grid = new FireGrid(2, 1, 6);
        var terrain = new TimberbornInitialEnvironmentCapture(grid, [0, 6],
            [new(2, 0, 0, false, false), new(8, 0, 0, false, false)], []);
        var states = new List<(TimberbornInitialEnvironmentCapture Capture, TimberbornMaterialBaseline Baseline)>();
        for (int pattern = 0; pattern < 125; pattern++)
        {
            var water = new List<TimberbornWaterColumnSample>();
            int code = pattern;
            foreach (var (x, floor, ceiling) in new[] { (0, 1, 3), (1, 1, 6), (0, 4, 6) })
            {
                int state = code % 5;
                code /= 5;
                if (state != 0) water.Add(new(x, 0, floor, ceiling, state > 2 ? 1.1f : 1, state % 2, 0));
            }
            var capture = terrain.RefreshFields(terrain.SoilSurfaces, water);
            states.Add((capture, TimberbornMaterialBaseline.FromEnvironment(capture)));
        }
        foreach (var a in states)
        foreach (var b in states)
            Assert.Equal(a.Baseline.Codes.SequenceEqual(b.Baseline.Codes), a.Capture.SameMaterialBaseline(b.Capture));
    }

    [Fact]
    public void AmbientSoilChangesReuseMaterialButGeometryChangesDoNot()
    {
        var grid = new FireGrid(1, 1, 4);
        var dry = new TimberbornInitialEnvironmentCapture(grid, [0], [new(1, 0, 0, false, false)], []);
        var wet = new TimberbornInitialEnvironmentCapture(grid, [0], [new(1, .5f, .2f, true, true)], []);
        var raised = new TimberbornInitialEnvironmentCapture(grid, [0, 1], [new(2, .5f, .2f, true, true)], []);
        Assert.False(dry.SameReadings(wet)); Assert.True(dry.SameMaterialBaseline(wet));
        Assert.False(wet.SameMaterialBaseline(raised));
        var world = new TimberbornInitialWorldCapture(grid, [], [], [], dry, new([]));
        var refreshed = world.WithEnvironment(wet);
        Assert.Same(world.Bodies, refreshed.Bodies);
        Assert.Same(world.InventoryDeclarations, refreshed.InventoryDeclarations);
        Assert.Same(wet, refreshed.Environment);
        Assert.Same(dry, world.Environment);
        Assert.False(world.SameReadings(refreshed));
        Assert.Equal(MaterialLayoutChange.None, world.CompareLayout(refreshed));
        Assert.Equal(MaterialLayoutChange.Environment, world.CompareLayout(world.WithEnvironment(raised)));
        Assert.Throws<ArgumentException>(() => world.WithEnvironment(new(new FireGrid(2, 1, 4), [], [], [])));
    }
}
