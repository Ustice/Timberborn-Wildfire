using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedConsequenceBatchTests
{
    private static readonly Guid Tree = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Crop = new("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Stock = new("00000000-0000-0000-0000-000000000003");
    private static readonly Guid Structure = new("00000000-0000-0000-0000-000000000004");
    private static readonly Guid[] Ids = [Tree, Crop, Stock, Structure];
    private static readonly NativeBurnTargetFamily[] Families = [NativeBurnTargetFamily.Tree, NativeBurnTargetFamily.Crop,
        NativeBurnTargetFamily.Stockpile, NativeBurnTargetFamily.Structure];
    private static readonly FireGrid Grid = new(4, 2, 1);

    [Fact]
    public void BuildingWarningsUseOnlyFreshFueledFlamesOnLiveNativeStructures()
    {
        var f = new Fixture();
        CellDelta Ignite(Guid owner, int? cell = null) =>
            f.Delta(owner, 0, cell) with { OldCell = PackedCell.Pack(15, 10, 3, 0, 0, 0) };
        var result = f.Consumer.Consume(1, [Ignite(Tree), Ignite(Crop), Ignite(Stock), Ignite(Structure),
            f.Delta(Stock, 0, 6), Ignite(Structure, 7) with { NewCell = PackedCell.SetBurningLevel(0, 1) }]);
        Assert.Equal([2, 3], result.BuildingIgnitions);
        f.Native.Live.Remove(Stock);
        Assert.Null(f.Consumer.Consume(2, [Ignite(Stock), f.Delta(Structure, 1)]).BuildingIgnitions);
    }

    [Fact]
    public void RepeatedSlotsShareAnOwnerCheckButKeepEveryLiveContribution()
    {
        var f = new Fixture();
        f.Native.Live.Remove(Structure);
        int reads = 0;
        f.Native.DuringInventoryRead = () => reads++;
        var batch = f.Consumer.Consume(17, [
            f.Delta(Structure, 2), f.Delta(Tree, 1), f.Delta(Crop, 1), f.Delta(Stock, 0),
            f.Delta(Structure, 3, 7), f.Delta(Crop, 2, 5), f.Delta(Tree, 1, 4), f.Delta(Stock, 0, 6)]);
        Assert.Equal(1, batch.NotLiveOwners);
        Assert.Equal(1, batch.StructureRollbackUnavailableOwners);
        Assert.Equal(1, reads);
        Assert.Equal(1, batch.Trees.CoalescedCellCount);
        Assert.Equal(1, batch.Crops.CoalescedCellCount);
        Assert.Equal(5, batch.Damage.TotalDamageApplied);
        Assert.Equal(0, f.Damage.States[Key(Structure)].DamageTaken);
    }

    [Fact]
    public void AQuietDeliveryStillReportsItsOwnTickAndClearsThePreviousHits()
    {
        var f = new Fixture();
        f.Consumer.Consume(10, [f.Delta(Tree, 2), f.Delta(Crop, 1)]);
        Assert.NotEmpty(f.Damage.LastAppliedEventsByTargetKey);
        var batch = f.Consumer.Consume(11, []);
        Assert.Equal(TimberbornTreeBurnConsequenceSummary.Empty with { Tick = 11 }, batch.Trees);
        Assert.Equal(TimberbornCropBurnConsequenceSummary.Empty with { Tick = 11 }, batch.Crops);
        Assert.Empty(f.Damage.LastAppliedEventsByTargetKey);
        Assert.Equal(2, f.Native.DamagePasses);
    }

    [Fact]
    public void MixedFamiliesShareOneBodyPassAndKeepSubsetTelemetry()
    {
        var f = new Fixture();
        var result = f.Consumer.Consume(1, [f.Delta(Tree, 15), f.Delta(Crop, 15), f.Delta(Stock, 2),
            f.Delta(Stock, 4, 6), f.Delta(Structure, 2)]);
        Assert.Equal(1, f.Native.DamagePasses);
        Assert.Equal(4, result.Damage.DamageAppliedTargetCount);
        Assert.Equal(0, result.Damage.DuplicateCellSuppressedCount);
        Assert.Equal(0, result.Trees.CoalescedCellCount);
        Assert.Equal(0, result.Crops.CoalescedCellCount);
        Assert.Equal(2, f.Damage.States[Key(Structure)].DamageTaken); // Body+inventory share one damage state.
        Assert.Equal(6, f.Damage.States[Key(Stock)].DamageTaken);
        Assert.Equal(4, result.Storage.DestroyedItems);
        Assert.Equal(2, result.Storage.LossCell);
        Assert.NotEmpty(f.Native.TreeCalls);
        Assert.NotEmpty(f.Native.CropCalls);
        Assert.Equal(2, result.StructureRollbackUnavailableOwners);
        Assert.False(result.Capabilities.StructureRollbackSupported);
    }

    [Fact]
    public void ExhaustedCellCannotCutTheOwnedTreeBeforeItsWholeBodyAccountingIsSpent()
    {
        var f = new Fixture(); f.Native.TreeYieldReceipt = 10;
        Assert.Equal(120, f.Damage.States[Key(Tree)].DamageCapacity);
        for (uint tick = 1; tick <= 8; tick++)
        {
            f.Consumer.Consume(tick, [f.Delta(Tree, 15)]);
            if (tick < 8) Assert.DoesNotContain(f.Native.TreeCalls, call => call.Kind == TimberbornTreeBurnConsequenceKind.MarkBurnedLeftover);
        }
        Assert.Single(f.Native.TreeCalls, call => call.Kind == TimberbornTreeBurnConsequenceKind.MarkBurnedLeftover);
        Assert.True(f.Damage.States[Key(Tree)].IsFullyDamaged);
    }

    [Theory]
    [InlineData(2)] // Stockpile role retains its physical constructed Structure body.
    [InlineData(3)] // SimpleOutput belongs to the same kind of physical body.
    public void LiveConstructedOwnerWithoutInventoryStillTakesBodyDamageAndReportsUnavailableEffects(int ownerIndex)
    {
        var f = new Fixture();
        Guid owner = Ids[ownerIndex];
        f.Native.InventoryAvailable.Remove(owner);
        var result = f.Consumer.Consume(2, [f.Delta(owner, 4)]);
        Assert.Equal(TimberbornBurnDamageTargetKind.Structure, f.Damage.States[Key(owner)].TargetKind);
        Assert.Equal(4, f.Damage.States[Key(owner)].DamageTaken);
        Assert.Equal(0, result.NotLiveOwners);
        Assert.Equal(1, result.Storage.UnavailableInventories);
        Assert.Equal(0, result.Storage.DestroyedItems);
        Assert.Null(result.Storage.LossCell);
        Assert.Equal(1, result.StructureRollbackUnavailableOwners);
        Assert.Empty(f.Native.InventoryCalls);
    }

    [Fact]
    public void TrailingUnknownRejectsAllFamiliesBeforeBodyOrNativeEffects()
    {
        var f = new Fixture();
        Assert.Throws<InvalidOperationException>(() => f.Consumer.Consume(3,
            [f.Delta(Tree, 15), f.Delta(Crop, 15), f.Delta(Stock, 15), new CellDelta(0, 0xffff, 0, 999, 1)]));
        Assert.Equal(0, f.Native.DamagePasses);
        Assert.Empty(f.Native.TreeCalls);
        Assert.Empty(f.Native.CropCalls);
        Assert.Empty(f.Native.InventoryCalls);
        Assert.All(f.Damage.States.Values, state => Assert.Equal(0, state.DamageTaken));
        Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void MissingRequiredAdapterFailsConstructionBeforeAnyBodyEffect()
    {
        var f = new Fixture();
        var invalid = f.Effects with { Crops = null! };
        Assert.Throws<ArgumentException>(() => new TimberbornOwnedDeltaConsumer(f.Registry, f.Damage, invalid,
            f.Guard, f.Registrations));
        Assert.Equal(0, f.Native.DamagePasses);
    }

    [Fact]
    public void LostTrailingBodyRegistrationRejectsBeforeEarlierDamageEvenForZeroFuelLoss()
    {
        var f = new Fixture();
        f.Damage.RemoveTarget(Key(Crop));
        Assert.Throws<InvalidOperationException>(() => f.Consumer.Consume(4, [f.Delta(Tree, 15), f.Delta(Crop, 0)]));
        Assert.Equal(0, f.Damage.States[Key(Tree)].DamageTaken);
        Assert.Empty(f.Native.TreeCalls);
    }

    [Fact]
    public void TreeCallbackFailurePoisonsSharedGuardAndStopsOtherFamilyEffects()
    {
        var f = new Fixture();
        var failure = new ApplicationException("native callback after tree mutation");
        f.Native.AfterTree = () => throw failure;
        Assert.Same(failure, Assert.Throws<ApplicationException>(() => f.Consumer.Consume(5,
            [f.Delta(Tree, 15), f.Delta(Crop, 15), f.Delta(Stock, 15)])));
        Assert.Equal(1, f.Native.TreeMutations);
        Assert.Contains(f.Native.TreeCalls, call => call.Kind == TimberbornTreeBurnConsequenceKind.KillTree);
        Assert.Empty(f.Native.CropCalls);
        Assert.Empty(f.Native.InventoryCalls);
        Assert.Equal(1, f.Native.DamagePasses);
        Assert.True(f.Guard.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(f.Guard.ThrowIfSaveUnsafe);
        Assert.Throws<InvalidOperationException>(() => f.Consumer.Consume(6, [f.Delta(Stock, 15)]));
        Assert.Equal(10, f.Native.Amounts[Stock]);
    }

    [Fact]
    public void EarlierFamilyDeletionMakesLaterNativeEffectsSkipExactOwner()
    {
        var f = new Fixture();
        f.Native.AfterTree = () => { f.Native.Live.Remove(Crop); f.Native.Live.Remove(Stock); };
        var result = f.Consumer.Consume(7, [f.Delta(Tree, 15), f.Delta(Crop, 15), f.Delta(Stock, 15)]);
        Assert.NotEmpty(f.Native.CropCalls); // Each raw crop call observes native disappearance itself.
        Assert.Equal(3, result.Damage.DamageAppliedTargetCount); // Body pass preceded the native callback.
        Assert.All(f.Native.CropResults, status => Assert.Equal(TimberbornCropBurnConsequenceStatus.NotLive, status));
        Assert.Equal(0, result.Crops.KilledCropCount);
        Assert.Equal(0, result.Crops.DestroyedGoodCount);
        Assert.Equal(1, result.Storage.NotLiveOwners);
        Assert.Empty(f.Native.InventoryCalls);
        Assert.Equal(10, f.Native.Amounts[Stock]);
    }

    [Fact]
    public void SaveAndRegistrationCannotInterleaveNativeFamilyCallback()
    {
        var f = new Fixture();
        f.Native.AfterTree = () =>
        {
            Assert.Throws<InvalidOperationException>(f.Guard.ThrowIfSaveUnsafe);
            Assert.Throws<InvalidOperationException>(() => f.Consumer.Register(f.Registrations[0]));
        };
        f.Consumer.Consume(8, [f.Delta(Tree, 15), f.Delta(Stock, 2)]);
        Assert.False(f.Guard.IsIndeterminate);
        f.Guard.ThrowIfSaveUnsafe();
    }

    [Fact]
    public void ConflictingBodyFamilyAndSelectedCropAliasRejectBeforeEffects()
    {
        var f = new Fixture(inventoryWitness:false);
        var second = new TimberbornBurnDamageTargetKey(TimberbornBurnDamageIdentity.ForEntity(Structure, NativeBurnTargetFamily.Stockpile));
        f.Damage.UpsertTarget(Grid, new(second, "SmallWarehouse.Folktails", [new(3, 0, 0)], 1));
        Assert.Throws<ArgumentException>(() => f.Consumer.Register(new(Structure, NativeBurnTargetFamily.Stockpile)));
        Assert.Throws<ArgumentException>(() => f.Consumer.Register(new(Crop, NativeBurnTargetFamily.SelectedCrop)));
        Assert.Equal(0, f.Native.DamagePasses);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InventoryReadCannotWithdrawAZeroLossOwnerBeforeAnotherBodyTakesDamage(bool committed)
    {
        var f = new Fixture();
        f.Native.DuringInventoryRead = () => Assert.True(f.Damage.RemoveTarget(Key(Crop)));
        CellDelta[] deltas = [f.Delta(Tree, 2), f.Delta(Stock, 0), f.Delta(Crop, 0)];
        if (committed)
            Assert.Throws<InvalidOperationException>(() => f.Consumer.ConsumeStep(() => new(deltas, 1)));
        else
            Assert.Throws<InvalidOperationException>(() => f.Consumer.Consume(1, deltas));
        Assert.False(f.Damage.States.ContainsKey(Key(Crop)));
        Assert.Equal(0, f.Native.DamagePasses);
        Assert.Equal(0, f.Damage.States[Key(Tree)].DamageTaken);
        Assert.Equal(committed, f.Guard.IsIndeterminate);
    }

    [Fact]
    public void PresenceCallbackCannotSubstituteAnotherRegistrationWithTheSameKey()
    {
        var f = new Fixture();
        f.Native.DuringIsLive = () =>
        {
            f.Native.DuringIsLive = null;
            f.Damage.UpsertTarget(Grid, new(Key(Tree), "Pine", [new(3, 0, 0)], 10));
        };
        Assert.Throws<InvalidOperationException>(() => f.Consumer.Consume(1, [f.Delta(Tree, 2)]));
        Assert.Equal(0, f.Native.DamagePasses);
        Assert.Equal(0, f.Damage.States[Key(Tree)].DamageTaken);
        Assert.False(f.Guard.IsIndeterminate);
    }

    [Fact]
    public void InventoryPreflightCannotSaveOrMutateAndReadFailureLeavesWorldSafe()
    {
        var f = new Fixture();
        var cause = new ApplicationException("inventory observation failed");
        int mutations = 0;
        f.Native.DuringInventoryRead = () =>
        {
            Assert.Throws<InvalidOperationException>(f.Guard.ThrowIfSaveUnsafe);
            Assert.Throws<InvalidOperationException>(() => f.Guard.TransferInventory(() => mutations++));
            Assert.Throws<InvalidOperationException>(() => f.Consumer.CaptureHistory());
            Assert.Throws<InvalidOperationException>(() => f.Consumer.Register(f.Registrations[0]));
            throw cause;
        };
        Assert.Same(cause, Assert.Throws<ApplicationException>(() => f.Consumer.Consume(1, [f.Delta(Stock, 2)])));
        Assert.Equal(0, mutations); Assert.Empty(f.Native.InventoryCalls);
        Assert.All(f.Damage.States.Values, state => Assert.Equal(0, state.DamageTaken));
        Assert.False(f.Guard.IsIndeterminate); f.Guard.ThrowIfSaveUnsafe();
        f.Native.DuringInventoryRead = null;
        Assert.Equal(1, f.Consumer.Consume(1, [f.Delta(Stock, 2)]).Storage.DestroyedItems);
    }

    private static TimberbornBurnDamageTargetKey Key(Guid id) => new(TimberbornBurnDamageIdentity.ForEntity(id,
        Families[Array.IndexOf(Ids, id)]));
    internal sealed class Fixture
    {
        internal readonly TimberbornNativeMaterialRegistry Registry = new(Grid, []);
        internal readonly NativeResourceTransaction Guard = new();
        internal readonly NativeFake Native = new();
        internal readonly TimberbornBurnDamageService Damage;
        internal readonly TimberbornOwnedNativeEffects Effects;
        internal readonly TimberbornOwnedBodyRegistration[] Registrations = Ids.Select((id, i) => new TimberbornOwnedBodyRegistration(id, Families[i])).ToArray();
        internal readonly TimberbornOwnedDeltaConsumer Consumer;
        internal Fixture(bool legacyWitness = false, bool inventoryWitness = true)
        {
            string[] specs = ["Pine", "Carrot", "SmallWarehouse.Folktails", "LumberMill.Folktails"];
            TimberbornMaterialPart[] parts = [TimberbornMaterialPart.Tree("Pine"), TimberbornMaterialPart.Crop("Carrot"),
                TimberbornMaterialPart.StoredGood("Log"), TimberbornMaterialPart.Building("LumberMill.Folktails")];
            Registry.Reconcile(Ids.Select((id, i) => new TimberbornMaterialProjection(id,
                [new(new(0, 0, 0), i), new(new(1, 0, 0), i + 4)], [parts[i]])), []);
            Damage = new(new TimberbornBurnDamageDescriptorCatalog([
                new("Pine", TimberbornBurnDamageTargetKind.Tree, TimberbornBurnMaterialKind.Wood, resourceYields: [new("Log", 10)],
                    burnableProfile: new("Pine", "tree", 8, 6, 3, false, false, true)),
                new("Carrot", TimberbornBurnDamageTargetKind.Crop, TimberbornBurnMaterialKind.Organic, resourceYields: [new("Carrot", 10)]),
                new("SmallWarehouse.Folktails", TimberbornBurnDamageTargetKind.Structure, TimberbornBurnMaterialKind.Constructed, constructionResources: [new("Log", 20)]),
                new("LumberMill.Folktails", TimberbornBurnDamageTargetKind.Structure, TimberbornBurnMaterialKind.Constructed, constructionResources: [new("Log", 20)])]), logSink: Native);
            Damage.RegisterTargets(Grid, Ids.Select((id, i) => new TimberbornBurnDamageTargetRegistration(Key(id), specs[i],
                [new(i, 0, 0), new(i, 1, 0)], 10)).ToArray());
            Effects = new(Native, Native, Native, Native, Native);
            var catalog=new TimberbornResourceFuelCatalog([new("Log", 2, 3, false, false, true)]);
            Consumer = legacyWitness ? TimberbornOwnedDeltaConsumer.CreateWithNativeDefinitions(Registry, Damage, Effects, Guard, NativeBodies(), catalog) :
                inventoryWitness ? Guard.CaptureAtRest(() => TimberbornOwnedDeltaConsumer.CreateWithCompleteNativeDefinitionsDuringCapture(
                    Registry,Damage,Effects,Guard,NativeBodies(), new(Ids.Select((id,i)=>new TimberbornBodyInventoryDeclarations(id,
                        i<2 ? [] : [Declaration(i)]))),catalog)) : new(Registry, Damage, Effects, Guard, Registrations,catalog);
        }
        internal static TimberbornInventoryDeclaration Declaration(int i) => new(i==2 ? TimberbornNativeInventoryRole.Stockpile : TimberbornNativeInventoryRole.SimpleOutput, i==2 ? "Stockpile" : "SimpleOutput");
        internal IReadOnlyList<TimberbornInitialMaterialBody> NativeBodies()=>Ids.Select((id,i)=>new TimberbornInitialMaterialBody(
            id,new[]{"Pine","Carrot","SmallWarehouse.Folktails","LumberMill.Folktails"}[i],new[]{TimberbornInitialBodyShape.Tree,TimberbornInitialBodyShape.Crop,
                TimberbornInitialBodyShape.Stockpile,TimberbornInitialBodyShape.Structure}[i],
            [new(new(0,0,0),i),new(new(1,0,0),i+4)],i<2 ? [new(TimberbornCapturedYieldRole.Cuttable,"Cuttable",i==0?"Log":"Carrot",10,
                i==0?"Log":"Carrot",10,true,true)] : [], i>=2 ? [new(Declaration(i),true,[new("Log",10)])] : [],i>=2 ? [new("Log",20)] : null)).ToArray();
        internal CellDelta Delta(Guid id, int loss, int? cell = null) => new(cell ?? Array.IndexOf(Ids, id),
            PackedCell.Pack(15, 10, 3, 0, 0, 1), PackedCell.Pack(15 - loss, 10, 3, 0, 0, 1),
            Registry.CaptureBindings().Entities.Single(binding => binding.EntityId == id).TargetId, cell >= 4 ? 2u : 1u);
    }
    internal sealed class NativeFake : ITimberbornOwnedBodyLiveness, ITimberbornLiveTreeBurnConsequenceApi,
        ITimberbornLiveCropBurnConsequenceApi, ITimberbornOwnedStorageInventoryApi, ITimberbornStoredGoodHazardConsequenceSink, ITimberbornFireLogSink
    {
        internal readonly HashSet<Guid> Live = [.. Ids];
        internal readonly HashSet<Guid> InventoryAvailable = [Stock, Structure];
        internal readonly Dictionary<Guid, int> Amounts = new() { [OwnedConsequenceBatchTests.Stock] = 10, [Structure] = 10 };
        internal readonly List<TimberbornTreeBurnConsequence> TreeCalls = [];
        internal readonly List<TimberbornCropBurnConsequence> CropCalls = [];
        internal readonly List<Guid> InventoryCalls = [];
        internal Action? AfterTree;
        internal Action? DuringIsLive;
        internal Action? DuringInventoryRead;
        internal int DamagePasses;
        internal int TreeMutations;
        internal int TreeYieldReceipt;
        internal readonly List<TimberbornCropBurnConsequenceStatus> CropResults = [];
        public bool IsLive(Guid id) { DuringIsLive?.Invoke(); return Live.Contains(id); }
        internal readonly Dictionary<Guid, TimberbornOwnedBodyPresence> PresenceOverrides = new();
        public TimberbornOwnedBodyPresence ObservePresence(Guid id)
        {
            DuringIsLive?.Invoke();
            return PresenceOverrides.TryGetValue(id, out var presence) ? presence :
                Live.Contains(id) ? TimberbornOwnedBodyPresence.Live : TimberbornOwnedBodyPresence.Absent;
        }
        public TimberbornTreeBurnConsequenceResult ApplyConsequence(TimberbornTreeBurnConsequence call)
        {
            TreeCalls.Add(call);
            if (!IsLive(call.EntityId)) return new(TimberbornTreeBurnConsequenceStatus.NotLive);
            if (call.Kind == TimberbornTreeBurnConsequenceKind.ReduceYield) return TreeYieldReceipt > 0 ?
                new(TimberbornTreeBurnConsequenceStatus.Applied, YieldLost: Math.Min(TreeYieldReceipt, call.YieldLost)) : new(TimberbornTreeBurnConsequenceStatus.Unavailable);
            TreeMutations++;
            AfterTree?.Invoke();
            return new(TimberbornTreeBurnConsequenceStatus.Applied);
        }
        public TimberbornCropBurnConsequenceResult ApplyConsequence(TimberbornCropBurnConsequence call)
        {
            CropCalls.Add(call);
            var status = !IsLive(call.EntityId) ? TimberbornCropBurnConsequenceStatus.NotLive :
                call.Kind == TimberbornCropBurnConsequenceKind.ReduceYield ? TimberbornCropBurnConsequenceStatus.Unavailable : TimberbornCropBurnConsequenceStatus.Applied;
            CropResults.Add(status);
            return new(status);
        }
        public TimberbornOwnedInventorySnapshot Read(TimberbornOwnedStorageRegistration owner)
        {
            DuringInventoryRead?.Invoke();
            return !IsLive(owner.EntityId)
            ? new(TimberbornOwnedInventoryStatus.NotLive, []) : owner.Declarations.Count == 0
                ? new(TimberbornOwnedInventoryStatus.Available, []) : !InventoryAvailable.Contains(owner.EntityId)
                ? new(TimberbornOwnedInventoryStatus.Unavailable, []) : new(TimberbornOwnedInventoryStatus.Available, [new(owner.Declarations.Single(), TimberbornOwnedInventoryStatus.Available, Amounts[owner.EntityId]>0 ? [new("Log", Amounts[owner.EntityId])] : [])]);
        }
        public TimberbornOwnedInventoryRemoval Consume(TimberbornOwnedStorageRegistration owner, TimberbornInventoryDeclaration declaration, TimberbornStoredGoodStack requested)
        {
            InventoryCalls.Add(owner.EntityId);
            int amount = Math.Min(Amounts[owner.EntityId], requested.Amount);
            Amounts[owner.EntityId] -= amount;
            return new(TimberbornOwnedInventoryStatus.Available, amount);
        }
        public TimberbornStoredGoodHazardConsequenceResult ApplyHazards(TimberbornStoredGoodBurnTarget target,
            TimberbornStoredGoodBurnConsequence consequence, IReadOnlyList<TimberbornStoredGoodHazardStack> stacks) => throw new Exception("No hazardous good is present.");
        internal Action? DuringRegistration;
        public void Info(string message)
        {
            if (message.StartsWith("wildfire_timberborn_burn_damage_applied ")) DamagePasses++;
            if (message.StartsWith("wildfire_timberborn_burn_damage_targets_registered ")) DuringRegistration?.Invoke();
        }
        public void Warning(string message) { }
    }
}
