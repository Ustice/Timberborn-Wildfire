using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornInitialMaterialBody ClosureBuilding(Guid id, int cell) => new(id,
        "LumberMill.Folktails", TimberbornInitialBodyShape.Structure,
        [new(new(0, 0, 0), cell)], [], [], [new("Log", 3)]);

    [Fact]
    public void RetainedStructuresFollowMovingHeatAndIndependentDamageThroughRestore()
    {
        using var f = new Fixture([ClosureBuilding(C, 3), Tree(B, 4), Building(A, 5)]);
        var registry = f.Session.Registry;
        var history = f.SaveCurrent().OwnedMaterial?.History;
        Assert.NotNull(history);
        var structures = new RetainedStructures(history.Owners, registry);
        var damage = f.Session.Damage;
        var original = damage.CaptureState();
        var storage = history.Owners.Single(owner => owner.EntityId == A);
        var first = Capture(B, C);
        Assert.Equal([new(A, false, false), new(C, false, true)], first);
        Assert.Equal([new(A, false, true), new(C, false, false)], Capture(A));

        damage.RestoreState([original.Single(state => state.TargetKey == storage.TargetKey) with { DamageTaken = 1 }]);
        Assert.Equal([new(A, true, true), new(C, false, false)], Capture(A));
        Assert.Equal([new(A, true, false), new(C, false, false)], Capture());
        damage.RestoreState(original);
        Assert.Equal([new(A, false, false), new(C, false, false)], Capture());
        Assert.Equal([new(A, false, false), new(C, false, true)], first);

        List<TimberbornOwnedStructureClosure> Capture(params Guid[] hot)
        {
            var result = new List<TimberbornOwnedStructureClosure>();
            structures.Capture(damage, hot.Select(registry.TargetIdFor).ToHashSet(), result);
            return result;
        }
    }

    [Fact]
    public void IncompleteRefreshCannotReplaceThePreviouslyVerifiedClosureFlags()
    {
        using var f = new Fixture([ClosureBuilding(A, 3), Building(C, 5)]);
        var registry = f.Session.Registry;
        var history = f.SaveCurrent().OwnedMaterial?.History;
        Assert.NotNull(history);
        var structures = new RetainedStructures(history.Owners, registry);
        var before = new List<TimberbornOwnedStructureClosure>();
        structures.Capture(f.Session.Damage, [], before);

        // First owner changes, then the second lookup fails. Reading the
        // original service again must discard the partially refreshed flags.
        using var other = new Fixture([ClosureBuilding(A, 3)]);
        var incomplete = other.Session.Damage;
        incomplete.RestoreState([incomplete.CaptureState().Single() with { DamageTaken = 1 }]);
        Assert.Throws<InvalidOperationException>(() => structures.Capture(incomplete, [], []));
        var after = new List<TimberbornOwnedStructureClosure>();
        structures.Capture(f.Session.Damage, [], after);
        Assert.Equal(before, after);
    }

    [Fact]
    public void OwnedStructureClosureRetainsDamageAcrossColdStepsAndExactRestore()
    {
        using var f = new Fixture([ClosureBuilding(A, 3)]);
        var api = new ClosureApi();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 1)); f.LifecycleStep();
        var saved = f.SaveCurrent();
        Assert.True(saved.Consequences.BurnDamageStates.Single().DamageTaken > 0);
        Assert.Equal(1, f.Session.SynchronizeStructureClosure(api).Closed);
        Assert.Equal(new(A, true, false), Assert.Single(api.Requests));
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(saved), TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent()));
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(saved,
            snapshot => new(snapshot), (_, _) => f.Current, f.Effects, f.Guard);
        Assert.Equal(1, api.Calls); // Staging neither blocks nor releases native buildings.
        Assert.Equal(1, restored.SynchronizeStructureClosure(api).Closed);
        Assert.Equal(new(A, true, false), Assert.Single(api.Requests));
    }

    [Fact]
    public void UndamagedStructureReopensOnlyAfterEveryOwnedCellCools()
    {
        var source = ClosureBuilding(A, 3);
        var body = new TimberbornInitialMaterialBody(A, source.SpecId, source.Shape,
            [new(new(0, 0, 0), 3), new(new(1, 0, 0), 4)], [], [], source.ConstructionResources);
        using var f = new Fixture([body]); var api = new ClosureApi();
        f.Session.Simulator.RegisterChange(new(3, SetHeat: 5)); f.LifecycleStep();
        Assert.Equal(1, f.Session.SynchronizeStructureClosure(api).Closed);
        f.Session.Simulator.RegisterChange(new(3, SetHeat: 0));
        f.Session.Simulator.RegisterChange(new(4, SetHeat: 5)); f.LifecycleStep();
        Assert.Equal(1, f.Session.SynchronizeStructureClosure(api).Closed);
        f.Session.Simulator.RegisterChange(new(4, SetHeat: 4)); f.LifecycleStep();
        Assert.Equal(1, f.Session.SynchronizeStructureClosure(api).Open);
        Assert.Equal(0, f.Session.Damage.States.Values.Single().DamageTaken);
    }

    [Fact]
    public void ReplacementAtSameCellDoesNotInheritRetiredOwnersClosure()
    {
        using var f = new Fixture([ClosureBuilding(A, 3)]); var api = new ClosureApi();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 1)); f.LifecycleStep();
        f.Session.SynchronizeStructureClosure(api);
        f.Native.Live.Remove(A); f.Native.Live.Add(B); f.Current = ObserveBodies([ClosureBuilding(B, 3)]);
        f.LifecycleStep();
        Assert.Equal(1, f.Session.SynchronizeStructureClosure(api).Open);
        Assert.Equal(new(B, false, false), Assert.Single(api.Requests));
    }

    [Fact]
    public void ClosureCallbackCannotReenterOrSaveAndFailurePreventsReplay()
    {
        using var f = new Fixture([ClosureBuilding(A, 3)]); var api = new ClosureApi();
        api.Callback = () =>
        {
            Assert.Throws<InvalidOperationException>(() => f.Save());
            Assert.Throws<InvalidOperationException>(() => f.Session.SynchronizeStructureClosure(api));
            throw new ApplicationException("native callback failed after blocking");
        };
        Assert.Throws<ApplicationException>(() => f.Session.SynchronizeStructureClosure(api));
        Assert.True(f.Guard.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(() => f.Session.SynchronizeStructureClosure(api));
        Assert.Throws<InvalidOperationException>(() => f.Save());
        Assert.Equal(1, api.Calls);
    }

    [Fact]
    public void IndependentClosureReadersMayKeepTheirSnapshotAfterAnotherPublication()
    {
        using var f = new Fixture([ClosureBuilding(A, 3)]);
        var api = new ClosureApi();
        f.Session.SynchronizeStructureClosure(api);
        var first = api.Requests;
        f.Session.Simulator.RegisterChange(new(3, SetHeat: 6));
        f.LifecycleStep();
        f.Session.SynchronizeStructureClosure(api);
        Assert.Equal(new(A, false, true), Assert.Single(api.Requests));
        Assert.Equal(new(A, false, false), Assert.Single(first));
    }

    [Fact]
    public void ClosureFiltersHotTreesAndReportsBuildingsInStableOrder()
    {
        using var f = new Fixture([ClosureBuilding(C, 3), Tree(B, 4), Building(A, 5)]);
        f.Session.Simulator.RegisterChange(new(3, SetHeat: 5));
        f.Session.Simulator.RegisterChange(new(4, SetHeat: 6));
        f.LifecycleStep();
        var api = new ClosureApi();
        f.Session.SynchronizeStructureClosure(api);
        Assert.Equal(new TimberbornOwnedStructureClosure[] { new(A, false, false), new(C, false, true) }, api.Requests);
        f.Native.Live.Remove(B);
        Assert.Throws<InvalidOperationException>(() => f.Session.SynchronizeStructureClosure(api));
        Assert.Equal(1, api.Calls);
    }

    [Fact]
    public void ClosureRejectsLostTreeAccountingEvenWhenAllBuildingsStillMatch()
    {
        using var f = new Fixture([ClosureBuilding(A, 3), Tree(B, 4)]);
        var api = new ClosureApi();
        f.Session.SynchronizeStructureClosure(api);
        Assert.Equal(new(A, false, false), Assert.Single(api.Requests));
        var tree = new TimberbornBurnDamageTargetKey(TimberbornBurnDamageIdentity.ForEntity(B, NativeBurnTargetFamily.Tree));
        Assert.True(f.Session.Damage.RemoveTarget(tree));
        Assert.Throws<InvalidOperationException>(() => f.Session.SynchronizeStructureClosure(api));
        Assert.Equal(1, api.Calls);
    }

    [Fact]
    public void ClosureRejectsRetiredOwnerReappearingBeforePublication()
    {
        using var f = new Fixture([Tree(A, 3), Building(B, 4)]);
        f.Native.Live.Remove(A);
        f.Current = ObserveBodies([Building(B, 4)]);
        f.LifecycleStep();
        f.Native.Live.Add(A);
        var api = new ClosureApi();
        Assert.Throws<InvalidOperationException>(() => f.Session.SynchronizeStructureClosure(api));
        Assert.Equal(0, api.Calls);
    }

    private sealed class ClosureApi : ITimberbornOwnedStructureClosureApi
    {
        internal IReadOnlyList<TimberbornOwnedStructureClosure> Requests = [];
        internal int Calls;
        internal Action? Callback;
        public TimberbornOwnedStructureClosureResult Synchronize(IReadOnlyList<TimberbornOwnedStructureClosure> structures)
        {
            Requests = structures; Calls++; Callback?.Invoke();
            return new(structures.Count(item => item.Closed), structures.Count(item => !item.Closed), 0);
        }
    }
}
