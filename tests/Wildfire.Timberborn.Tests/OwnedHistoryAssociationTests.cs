using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    [Fact]
    public void DamageRunsMatchFreshRegistrationsAcrossAdjacentArrivalsAndRetirements()
    {
        // The three positions can each stay empty, arrive, retire or survive.
        TimberbornInitialMaterialBody[] trees = [Tree(A, 3), Tree(B, 4), Tree(C, 5)];
        TimberbornInitialMaterialBody[] Select(int mask) =>
            trees.Where((_, i) => (mask & (1 << i)) != 0).ToArray();

        for (int prior = 0; prior < 8; prior++)
        {
            using var f = new Fixture(Select(prior));
            var history = f.Save().OwnedMaterial!.History!;
            var before = new TimberbornDamageReadings().Capture(f.Session.Damage);
            var ids = history.Owners.Select(owner => owner.EntityId).ToArray();
            for (int next = 0; next < 8; next++)
            {
                var current = Select(next);
                f.Native.Live.Clear();
                f.Native.Live.UnionWith(current.Select(body => body.EntityId));
                f.Current = ObserveBodies(current);
                var plan = TimberbornOwnedMembershipPlan.Build(history, before, f.CaptureLifecycle(Grid, ids));
                using var expected = new Fixture(current);
                Assert.Equal(expected.Save().Consequences.BurnDamageStates, plan.Consequences.BurnDamageStates);
                var survivors = before.BurnDamageStates.Intersect(plan.Consequences.BurnDamageStates);
                foreach (var row in survivors)
                    Assert.Same(row, plan.Consequences.BurnDamageStates.Single(entry => entry.TargetKey == row.TargetKey));
            }
        }
    }

    [Fact]
    public void ShiftedOwnersShareOnlyTheRowsThatStillMatchAfterTheStep()
    {
        using var f = new Fixture([Tree(B, 4)]);
        var reader = new TimberbornDamageReadings();
        var before = reader.Capture(f.Session.Damage);
        var history = f.Save().OwnedMaterial!.History!;
        f.Native.Live.Add(A);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4)]);
        var plan = TimberbornOwnedMembershipPlan.Build(history, before, f.CaptureLifecycle(Grid, [B]));
        var staged = plan.Consequences;
        Assert.Same(Assert.Single(before.BurnDamageStates), staged.BurnDamageStates[1]);
        Assert.Same(staged.BurnDamageStates, ((System.Collections.ICollection)staged.BurnDamageStates).SyncRoot);

        f.LifecycleStep();
        var service = f.Session.Damage;
        Assert.Same(staged, reader.Capture(service, staged));
        var states = service.CaptureState().ToArray();
        states[1] = states[1] with { DamageTaken = 1, LastDamagedTick = 1 };
        service.RestoreState(states);
        var hit = reader.Capture(service, staged);
        Assert.Equal(TimberbornWildfirePersistenceCodec.CaptureConsequences(service).BurnDamageStates, hit.BurnDamageStates);
        Assert.Same(staged.BurnDamageStates[0], hit.BurnDamageStates[0]);
        Assert.Equal(0, staged.BurnDamageStates[1].DamageTaken);
        Assert.Equal(1, hit.BurnDamageStates[1].DamageTaken);
        Assert.Same(hit, reader.Capture(service, staged));

        f.AssertCompleteRestore(f.Save());
    }

    [Fact]
    public void FirstReadOwnsItsRowsEvenWhenAnIndependentLedgerMatches()
    {
        using var f = new Fixture();
        var service = f.Session.Damage;
        var expected = TimberbornWildfirePersistenceCodec.CaptureConsequences(service);
        var independent = expected.BurnDamageStates.ToArray();
        var captured = new TimberbornDamageReadings().Capture(service, new(independent));
        independent[1] = independent[0];
        Assert.Equal(expected.BurnDamageStates, captured.BurnDamageStates);
    }

    [Fact]
    public void CapturedDamageAndHistoryKeepTheirBackingArraysPrivateAcrossMembershipChanges()
    {
        using var f = new Fixture();
        var reader = new TimberbornDamageReadings();
        CheckPublication();
        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.LifecycleStep();
        CheckPublication();

        void CheckPublication()
        {
            var history = f.Save().OwnedMaterial!.History!;
            CheckRows(reader.Capture(f.Session.Damage).BurnDamageStates);
            CheckRows(history.Owners);
            CheckRows(history.Natural);
            CheckRows(history.StorageCredits);
            foreach (var witness in history.NativeDefinitions!.Definitions)
            {
                CheckRows(witness.Yields);
                CheckRows(witness.InventoryDeclarations!);
                if (witness.BuildingCost is { } cost) CheckRows(cost);
            }
            var profile = history.Owners[0].Profile!;
            CheckRows(profile.MissingResources);
            CheckRows(profile.AccountedResources);
            CheckRows(profile.ResourceYields);
            CheckRows(profile.ConstructionResources);
        }

        // ReadOnlyCollection can expose an array through its synchronization root.
        static void CheckRows<T>(IReadOnlyList<T> rows)
        {
            if (rows is System.Collections.ICollection collection)
                Assert.Same(rows, collection.SyncRoot);
        }
    }

    [Fact]
    public void AssociationPublishesImmutableOwnerOrderWithoutCopyingEveryGuid()
    {
        const int count = 4096;
        var owners = Enumerable.Range(1, count).Select(i => new OwnedConsequenceOwner(
            new Guid(i, 0, 0, new byte[8]), NativeBurnTargetFamily.Structure,
            OwnedBodyRetention.RetiredNativeOwner, null)).ToArray();
        var history = new TimberbornOwnedConsequenceSnapshot(owners.Reverse(), [], []);
        TimberbornMaterialSlotBinding[] slots = [new(new(0, 0, 0), 1)];
        var entities = owners.Select((owner, i) =>
            new TimberbornMaterialEntityBinding(owner.EntityId, (uint)i + 1, 2, slots)).ToArray();
        var bindings = new TimberbornMaterialBindingSnapshot(1, count + 1, entities);
        var first = new OwnedHistoryAssociation(history, bindings);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var second = new OwnedHistoryAssociation(history, bindings);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        // Allow room for damage counters and fixed overhead, but no extra Guid per owner.
        Assert.InRange(allocated, 0, count * 8);
        Assert.NotSame(first.Ids, second.Ids);
        Assert.Equal(owners.Select(o => o.EntityId), second.Ids);
        var has = OwnedHistoryAssociation.OwnerLookup(second.Ids);
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(owners[i].EntityId, second.Ids[i]);
            Assert.True(has(owners[i].EntityId));
        }
        Assert.False(has(Guid.Empty));
        Assert.False(has(new Guid(count + 1, 0, 0, new byte[8])));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StockSharingTheBaseCannotHideAMissingOrExtraTreeCoordinate(bool published)
    {
        bool Matches(TimberbornMaterialSlotBinding[] slots, TimberbornCellCoordinates[] cells) =>
            published
                ? OwnedHistoryAssociation.SameFootprint(new PublishedSlots(slots), new PublishedRows<TimberbornCellCoordinates>(cells))
                : OwnedHistoryAssociation.SameFootprint(slots, cells);

        TimberbornMaterialSlotBinding ground = new(new(0, 0, 0), 1);
        TimberbornMaterialSlotBinding top = new(new(0, 0, 1), 2);
        var stock = ground with { SlotId = 3, MaterialGeneration = 1 };
        TimberbornCellCoordinates[] tree = [ground.LocalCoordinates, top.LocalCoordinates];
        Assert.True(Matches([ground, top, stock], tree));
        Assert.True(Matches([top, ground, stock], tree));
        Assert.False(Matches([ground, stock], tree));
        Assert.False(Matches([ground, top, stock], [ground.LocalCoordinates]));
        Assert.False(Matches(
            [ground, top, stock with { LocalCoordinates = new(0, 1, 0) }], tree));
    }

    [Theory]
    [InlineData(2, 2, 3)]
    [InlineData(1, 3, 3)]
    [InlineData(1, 2, 4)]
    public void FootprintChecksReadEveryAxisAfterAnEarlierMatch(int x, int y, int z)
    {
        TimberbornCellCoordinates origin = new(0, 0, 0), tip = new(1, 2, 3);
        var slots = new PublishedSlots([new(origin, 1), new(tip, 2)]);
        var cells = new PublishedRows<TimberbornCellCoordinates>([origin, tip]);
        Assert.True(OwnedHistoryAssociation.SameFootprint(slots, cells));

        var moved = new TimberbornCellCoordinates(x, y, z);
        var changed = new PublishedSlots([slots[0], new(moved, 2)]);
        Assert.False(OwnedHistoryAssociation.SameFootprint(changed, cells));

        var coordinates = cells.ToList();
        var view = coordinates.AsReadOnly();
        Assert.True(OwnedHistoryAssociation.SameFootprint(slots, view));
        coordinates[1] = moved;
        Assert.False(OwnedHistoryAssociation.SameFootprint(slots, view));
        Assert.True(OwnedHistoryAssociation.SameFootprint(changed, view));
    }

    [Fact]
    public void ReadOnlyBindingCopiesStillNeedTheirOwnOrderAndUniquenessChecks()
    {
        using var f = new Fixture();
        var material = f.Save().OwnedMaterial!;
        var bindings = material.Bindings;
        var first = bindings.Entities[0];
        var last = bindings.Entities[1];
        var reversed = bindings with { Entities = new PublishedRows<TimberbornMaterialEntityBinding>([last, first]) };

        Assert.Equal([A, B], new OwnedHistoryAssociation(material.History!, reversed).Ids);
        Assert.Same(last, reversed.Entities[0]);

        var duplicate = bindings with { Entities = new PublishedRows<TimberbornMaterialEntityBinding>([first, last, last]) };
        Assert.Throws<ArgumentException>(() => new OwnedHistoryAssociation(material.History!, duplicate));
    }

    [Fact]
    public void RecheckingAnIndependentListSeesReorderedReplacedAndDuplicateBindings()
    {
        using var f = new Fixture();
        var material = f.Save().OwnedMaterial!;
        var entries = material.Bindings.Entities.ToList();
        var bindings = material.Bindings with { Entities = entries.AsReadOnly() };
        OwnedHistoryAssociation Read() => new(material.History!, bindings);

        Assert.Equal([A, B], Read().Ids);
        entries.Reverse();
        Assert.Equal([A, B], Read().Ids);
        Assert.Equal([B, A], entries.Select(entry => entry.EntityId));

        var first = entries[0];
        entries[0] = first with { Slots = first.Slots.Skip(1).ToList() };
        Assert.Throws<ArgumentException>(() => Read());
        entries[0] = first;
        entries.Add(first);
        Assert.Throws<ArgumentException>(() => Read());
        entries.RemoveAt(2);
        Assert.Equal([A, B], Read().Ids);
    }

    [Fact]
    public void IndependentBindingsMustReadTheCurrentGenerationEvenAfterAnEarlierMatch()
    {
        var history = new TimberbornOwnedConsequenceSnapshot([], [], []);
        TimberbornMaterialSlotBinding[] slots = [new(new(0, 0, 0), 1)];
        var input = new TimberbornMaterialBindingSnapshot(1, 2, [new(A, 1, 2, slots)]);
        _ = new OwnedHistoryAssociation(history, input);
        slots[0] = slots[0] with { MaterialGeneration = 1 };
        Assert.Throws<ArgumentException>(() => new OwnedHistoryAssociation(history, input));
    }

    [Fact]
    public void AdmissionCanReuseOnlyThePublishedOwnerSetThatSuppliedItsAnswers()
    {
        using var f = new Fixture();
        var material = f.Save().OwnedMaterial!;
        var ids = new OwnedHistoryAssociation(material.History!, material.Bindings).Ids;
        var history = new NativeAdmissionHistory(ids);
        Assert.True(history.WasOwned(A));
        Assert.False(history.WasOwned(C));
        Assert.True(history.Matches(ids));
        Assert.True(history.Matches([A]));
        Assert.False(history.Matches([B]));

        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.LifecycleStep();
        var next = f.Save().OwnedMaterial!;
        Assert.False(history.Matches(new OwnedHistoryAssociation(next.History!, next.Bindings).Ids));
        Assert.True(history.Matches(ids));
    }

    [Fact]
    public void OwnerIndexHandlesUnsortedAndExtraBindingsWithoutLosingWitnesses()
    {
        using var f = new Fixture();
        var save = f.Save();
        var material = save.OwnedMaterial!;
        var bindings = material.Bindings;
        var a = bindings.Entities.Single(b => b.EntityId == A);
        var b = bindings.Entities.Single(b => b.EntityId == B);
        var spare = a with { EntityId = C, TargetId = bindings.NextTargetId };
        OwnedHistoryAssociation Read(params TimberbornMaterialEntityBinding[] entries) =>
            new(material.History!, bindings with { Entities = entries, NextTargetId = bindings.NextTargetId + 1 });
        var simulation = material.CaptureSimulation();
        var reversed = Read(spare, b, a);
        Assert.Equal([A, B], reversed.Ids);
        var admitted = OwnedHistoryAssociation.OwnerLookup(reversed.Ids);
        Assert.True(admitted(A));
        Assert.True(admitted(B));
        Assert.False(admitted(C)); // Has a binding, but no history.
        var restoring = OwnedHistoryAssociation.OwnerLookup(new[] { B, C, A });
        Assert.True(restoring(A));
        Assert.True(restoring(C));
        Assert.False(restoring(Guid.Empty));
        reversed.Validate(simulation, save.Consequences);
        Assert.Throws<ArgumentException>(() => Read(a, spare));
        Assert.Throws<ArgumentException>(() => Read(a, b, a));
        Assert.Throws<ArgumentException>(() => Read(spare, b, spare, a));
        Assert.Throws<ArgumentException>(() => Read(b with { Slots = [] }, a));
        var damage = save.Consequences.BurnDamageStates;
        Assert.Throws<ArgumentException>(() => reversed.Validate(simulation, new([damage[0], damage[0]])));
        reversed.Validate(simulation, new([damage[1], damage[0]]));
        var authority = simulation.MaterialAuthority;
        Assert.Throws<ArgumentException>(() => reversed.Validate(simulation with
        {
            MaterialAuthority = authority with { KnownSlots = [.. authority.KnownSlots, new(spare.TargetId, 1)] }
        }, save.Consequences));
    }

    [Fact]
    public async Task BackgroundIndexRejectsMissingBindingsWithoutPoisoningThePublishedHistory()
    {
        using var f = new Fixture();
        var saved = f.Save();
        var material = saved.OwnedMaterial!;
        var history = material.History!;
        var bindings = material.Bindings;
        var missing = bindings with { Entities = [bindings.Entities[0]] };
        var rejected = OwnedHistoryAssociation.BuildAsync(history, missing);
        var valid = OwnedHistoryAssociation.BuildAsync(history, bindings);

        // Handoff planning reads these same immutable rows while the index is built.
        Assert.Equal([A, B], history.Retention.Select(row => row.Key));
        await Assert.ThrowsAsync<ArgumentException>(() => rejected);
        var association = await valid;
        Assert.True(association.Matches(history, bindings));
        Assert.False(association.Matches(history, missing));
        association.Validate(material.CaptureSimulation(), saved.Consequences);
        Assert.Equal([A, B], association.Ids);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutOfOrderDamageStillRequiresEveryOwnerExactlyOnceAfterARetry(bool published)
    {
        using var f = new Fixture();
        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.LifecycleStep();
        var saved = f.Save();
        var material = saved.OwnedMaterial!;
        var simulation = material.CaptureSimulation();
        var history = material.History!;
        var index = new OwnedHistoryAssociation(history, material.Bindings);
        var rows = history.Owners.Select(o => saved.Consequences.BurnDamageStates
            .Single(row => row.TargetKey == o.TargetKey.StableId)).ToArray();

        // Reject repeats both on the forward walk and after a skipped owner
        // has been consumed. The same index must recover after each failure.
        foreach (var first in rows)
        foreach (var second in rows)
        foreach (var third in rows)
        {
            var entries = new[] { first, second, third };
            TimberbornConsequencePersistenceSnapshot ledger = new(published
                ? new PublishedRows<TimberbornBurnDamagePersistenceEntry>(entries) : entries.ToList());
            if (first == second || first == third || second == third)
                Assert.Throws<ArgumentException>(() => index.Validate(simulation, ledger));
            else
                index.Validate(simulation, ledger);
        }
        Assert.Throws<ArgumentException>(() => index.Validate(simulation, new([rows[2], rows[1]])));
        Assert.Throws<ArgumentException>(() => index.Validate(simulation,
            new([rows[2], rows[1], rows[0] with { LastDamagedTick = simulation.Tick + 1 }])));
        index.Validate(simulation, new([rows[2], rows[1], rows[0]]));
        index.Validate(simulation, new(rows));
    }

    [Fact]
    public void ReusedRemnantIndexRequiresCurrentDamageEvenWithTheSameBurnReceipts()
    {
        using var f = new Fixture([ThreeCellTree()]);
        for (int cell = 3; cell <= 5; cell++) f.Session.Simulator.RegisterChange(new(cell, SetFuel: 0));
        f.LifecycleStep();
        var saved = f.Save();
        var material = saved.OwnedMaterial!;
        var simulation = material.CaptureSimulation();
        var index = new OwnedHistoryAssociation(material.History!, material.Bindings);
        var remnant = ObserveTreeRemnant();
        var burned = Assert.Single(saved.Consequences.BurnDamageStates);
        Assert.True(burned.DamageTaken > 0);
        index.Validate(simulation, saved.Consequences);
        Assert.Empty(index.DetachedHarvests(remnant));

        index.Validate(simulation, new([burned with { DamageTaken = burned.DamageTaken - 1 }]));
        Assert.Throws<NotSupportedException>(() => index.DetachedHarvests(remnant));
        Assert.Equal(A, Assert.Single(index.DetachedHarvests(ObserveTreeRemnant(emptyHarvest: true))));
        Assert.Throws<ArgumentException>(() => index.Validate(simulation, new([burned, burned])));
        index.Validate(simulation, saved.Consequences);
        Assert.Empty(index.DetachedHarvests(remnant));
    }

    [Fact]
    public void CapturedDamageCannotSurviveARewindOrAPartialReindex()
    {
        using var f = new Fixture([ThreeCellTree()]);
        for (int cell = 3; cell <= 5; cell++) f.Session.Simulator.RegisterChange(new(cell, SetFuel: 0));
        f.LifecycleStep();
        var material = f.Save().OwnedMaterial!;
        var simulation = material.CaptureSimulation();
        var index = new OwnedHistoryAssociation(material.History!, material.Bindings);
        var reader = new TimberbornDamageReadings();
        var captured = reader.Capture(f.Session.Damage);
        var burned = Assert.Single(captured.BurnDamageStates);
        Assert.True(burned.LastDamagedTick > 0);
        index.Validate(simulation, captured);
        index.Validate(simulation, reader.Capture(f.Session.Damage));
        Assert.Throws<ArgumentException>(() => index.Validate(simulation with { Tick = burned.LastDamagedTick - 1 }, captured));
        index.Validate(simulation, captured);
        Assert.Empty(index.DetachedHarvests(ObserveTreeRemnant()));

        // The same independent wrapper can expose new or invalid rows later.
        var rows = new[] { burned };
        var independent = new TimberbornConsequencePersistenceSnapshot(rows);
        index.Validate(simulation, independent);
        rows[0] = burned with { DamageTaken = -1 };
        Assert.Throws<ArgumentException>(() => index.Validate(simulation, independent));
        index.Validate(simulation, captured);
        Assert.Empty(index.DetachedHarvests(ObserveTreeRemnant()));
    }

    [Fact]
    public void NewOwnerIndexIsReadyOnTheNextStepButDoesNotProveStationarity()
    {
        using var f = new Fixture();
        f.LifecycleStep();
        f.Native.Live.Add(C);
        f.Current = ObserveBodies([Tree(A, 3), Tree(B, 4), Building(C, 5)]);
        f.LifecycleStep();
        AssertLifecycleProfile("layout_change=Membership ", f.Session.LastLifecycleProfile);

        Assert.Equal(3u, f.LifecycleStep()!.Value.Step.Tick);
        AssertLifecycleProfile("history_reused=True ", f.Session.LastLifecycleProfile);
        AssertLifecycleProfile("stationary_reconciled=False ", f.Session.LastLifecycleProfile);
        f.AssertCompleteRestore(f.Save());
    }
}
