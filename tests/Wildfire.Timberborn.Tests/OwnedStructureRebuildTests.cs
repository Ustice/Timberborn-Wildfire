using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornInitialMaterialBody RebuildBody(Guid id) => new(id, "HaulingPost.IronTeeth",
        TimberbornInitialBodyShape.Structure, [new(new(0, 0, 0), 3), new(new(1, 0, 0), 4)], [], [],
        [new("Log", 20), new("Plank", 10)]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PaidReplacementRetiresOriginalHistoryAndHasNoFuelBeforeNativeCompletion(bool partial)
    {
        using var f = new Fixture([RebuildBody(A)]);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: partial ? (byte)4 : (byte)0)); f.LifecycleStep();
        var old = f.SaveCurrent(); var original = old.OwnedMaterial!.CaptureSimulation();
        var api = new RebuildApi
        {
            Create = () =>
            {
                Assert.Throws<InvalidOperationException>(() => f.Save());
                f.Native.Live.Remove(A); f.Native.Live.Add(B);
                f.Current = ObserveBodies([], excluded: [new(B, "HaulingPost.IronTeeth", TimberbornInitialCaptureExclusion.PendingConstruction)]);
                return B;
            }
        };
        Assert.Equal(B, partial ? f.Session.RebuildDamagedStructure(A, api) : f.Session.RebuildDestroyedStructure(3, api));
        Assert.Equal(A, api.Request!.EntityId);
        Assert.Equal(RebuildBody(A).ConstructionResources, api.Request.Profile.ConstructionResources);
        Assert.Throws<InvalidOperationException>(() => f.SaveCurrent()); // Native retirement must be admitted before saving.
        // Normal player saving admits that membership even when the game is paused before its next fire tick.
        var paused = f.SaveNative();
        Assert.Equal(original.Cells, paused.OwnedMaterial!.CaptureSimulation().Cells);
        Assert.Equal(original.Tick, paused.OwnedMaterial.CaptureSimulation().Tick);
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, Assert.Single(paused.OwnedMaterial.History!.Owners).Retention);
        f.AssertCompleteRestore(paused);
        f.LifecycleStep();
        var pending = f.SaveCurrent(); var pendingSim = pending.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, Assert.Single(pending.OwnedMaterial.History!.Owners).Retention);
        Assert.All(pendingSim.TargetIds, target => Assert.Equal(0u, target));
        Assert.Equal(2, pendingSim.MaterialAuthority.Archives.Length);
        Assert.Equal((uint)original.Cells[3], pendingSim.MaterialAuthority.Archives.Single(row => row.Identity.SlotId == 1).PackedCell);
        Assert.Equal((uint)original.Cells[4], pendingSim.MaterialAuthority.Archives.Single(row => row.Identity.SlotId == 2).PackedCell);
        f.AssertCompleteRestore(pending);
        // This observation represents ordinary native construction completion, not a repair-side fuel write.
        f.Current = ObserveBodies([RebuildBody(B)]); f.LifecycleStep();
        var finished = f.SaveCurrent(); var next = finished.OwnedMaterial!.CaptureSimulation();
        Assert.NotEqual(original.TargetIds[3], next.TargetIds[3]);
        Assert.Equal(5, PackedCell.Fuel(next.Cells[3]));
        Assert.Equal(pendingSim.MaterialAuthority.Archives, next.MaterialAuthority.Archives);
        Assert.Equal(OwnedBodyRetention.RetiredNativeOwner, finished.OwnedMaterial.History!.Owners.Single(owner => owner.EntityId == A).Retention);
        Assert.Equal(0, Assert.Single(finished.Consequences.BurnDamageStates).DamageTaken);
        f.AssertCompleteRestore(finished);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 5)]
    public void PlayerRebuildRejectsHealthyOrHotBuildingsWithoutMutation(bool damaged, byte heat)
    {
        using var f = new Fixture([RebuildBody(A)]); var api = new RebuildApi();
        if (damaged) f.Session.Simulator.RegisterChange(new(3, SetFuel: 4));
        f.Session.Simulator.RegisterChange(new(4, SetHeat: heat)); f.LifecycleStep();
        var before = TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent());
        Assert.Throws<InvalidOperationException>(() => f.Session.RebuildDamagedStructure(A, api));
        Assert.Null(api.Request); Assert.False(f.Guard.IsIndeterminate);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent()));
    }

    [Fact]
    public void PlayerRebuildCannotSelectAnotherOwnerThroughItsFormerCell()
    {
        using var f = new Fixture([RebuildBody(B)]); var api = new RebuildApi();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 4)); f.LifecycleStep();
        var before = TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent());
        Assert.Throws<InvalidOperationException>(() => f.Session.RebuildDamagedStructure(A, api));
        Assert.Null(api.Request); Assert.False(f.Guard.IsIndeterminate);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent()));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 5)]
    public void RebuildRejectsPartialDamageOrAnyHotOwnedCellBeforeNativePreparation(bool destroyed, byte heat)
    {
        using var f = new Fixture([RebuildBody(A)]); var api = new RebuildApi();
        f.Session.Simulator.RegisterChange(new(3, SetFuel: destroyed ? (byte)0 : (byte)4));
        f.Session.Simulator.RegisterChange(new(4, SetHeat: heat)); f.LifecycleStep();
        var before = TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent());
        Assert.Throws<InvalidOperationException>(() => f.Session.RebuildDestroyedStructure(3, api));
        Assert.Null(api.Request); Assert.False(f.Guard.IsIndeterminate);
        Assert.Equal(before, TimberbornWildfirePersistenceCodec.Encode(f.SaveCurrent()));
    }

    [Fact]
    public void RebuildPreparationFailureIsSafeButMutationFailurePreventsReplay()
    {
        using var f = new Fixture([RebuildBody(A)]);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 0)); f.LifecycleStep();
        var api = new RebuildApi { RejectPreparation = true };
        Assert.Throws<NotSupportedException>(() => f.Session.RebuildDestroyedStructure(3, api));
        Assert.False(f.Guard.IsIndeterminate); Assert.NotNull(f.SaveCurrent());
        api.RejectPreparation = false; api.Create = () => throw new ApplicationException("native creation failed after deletion");
        Assert.Throws<ApplicationException>(() => f.Session.RebuildDestroyedStructure(3, api));
        Assert.True(f.Guard.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(() => f.Session.RebuildDestroyedStructure(3, api));
        Assert.Throws<InvalidOperationException>(() => f.Save());
    }

    [Fact]
    public void RebuildCannotReturnOriginalIdentity()
    {
        using var f = new Fixture([RebuildBody(A)]);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 0)); f.LifecycleStep();
        Assert.Throws<InvalidOperationException>(() => f.Session.RebuildDestroyedStructure(3, new RebuildApi { Create = () => A }));
        Assert.True(f.Guard.IsIndeterminate);
    }

    private sealed class RebuildApi : ITimberbornOwnedStructureRebuildApi
    {
        internal TimberbornOwnedStructureRebuildRequest? Request;
        internal bool RejectPreparation;
        internal Func<Guid> Create = () => B;
        public Func<Guid> Prepare(TimberbornOwnedStructureRebuildRequest request)
        {
            if (RejectPreparation) throw new NotSupportedException("unsupported native body");
            Request = request; return Create;
        }
    }
}
