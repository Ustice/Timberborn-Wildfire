using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Consequences;

/// <summary>
/// One owned batch: complete identity preflight, one body reducer, then concrete family effects under
/// the runtime's shared save guard. No legacy cell-routing or family wrapper is called.
/// </summary>
public sealed partial class TimberbornOwnedDeltaConsumer
{
    private readonly TimberbornOwnedBurnOrigins _origins;
    private readonly TimberbornBurnDamageService _damage;
    private readonly ITimberbornOwnedBodyLiveness _bodies;
    private readonly INativeResourceMutationGuard _guard;
    private readonly TimberbornTreeBurnConsequenceSink _trees;
    private readonly TimberbornCropBurnConsequenceSink _crops;
    private readonly TimberbornOwnedStorageBurnSink _storage;
    private bool _consuming;
    public static readonly TimberbornOwnedConsequenceCapabilities Capabilities = new(true, true, true, false);

    public TimberbornOwnedDeltaConsumer(TimberbornNativeMaterialRegistry origins, TimberbornBurnDamageService damage,
        TimberbornOwnedNativeEffects effects, INativeResourceMutationGuard guard,
        IEnumerable<TimberbornOwnedBodyRegistration> registrations, TimberbornResourceFuelCatalog? catalog = null)
    {
        _origins = new(origins);
        _damage = damage ?? throw new ArgumentNullException(nameof(damage));
        if (effects is null) throw new ArgumentNullException(nameof(effects));
        _bodies = effects.Bodies ?? throw new ArgumentException("Exact native body liveness is required.", nameof(effects));
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));
        _trees = new(damage, effects.Trees ?? throw new ArgumentException("Tree effect adapter is required.", nameof(effects)));
        _crops = new(damage, effects.Crops ?? throw new ArgumentException("Crop effect adapter is required.", nameof(effects)));
        _storage = new(effects.Inventory ?? throw new ArgumentException("Storage inventory adapter is required.", nameof(effects)),
            effects.StorageHazards ?? throw new ArgumentException("Storage hazard adapter is required.", nameof(effects)),
            catalog ?? TimberbornResourceFuelCatalog.Default, StorageOwner) { Flare = effects.Flare };
        foreach (var registration in registrations) Register(registration);
    }

    internal void FollowProjection(TimberbornNativeMaterialRegistry current, TimberbornNativeMaterialRegistry next,
        TimberbornBurnDamageService damage)
    {
        if (_consuming || !ReferenceEquals(_damage, damage))
            throw new InvalidOperationException("Cannot transfer a busy or replaced damage consumer.");
        _origins.FollowProjection(current, next);
    }

    public bool HasTransientStorageFuelCredit => _storage.HasTransientFuelCredit;

    public void Register(TimberbornOwnedBodyRegistration registration)
    {
        _guard.ThrowIfSaveUnsafe();
        if (_consuming) throw new InvalidOperationException("Cannot change owned body registrations during delivery.");
        if (_nativeDefinitions is not null) throw new NotSupportedException("Witnessed native admission requires a complete lifecycle update; legacy registration is unavailable.");
        if (registration is null) throw new ArgumentNullException(nameof(registration));
        var key = new TimberbornBurnDamageTargetKey(TimberbornBurnDamageIdentity.ForEntity(registration.EntityId, registration.Family));
        if (!_damage.TryGetState(key, out var state) || !MatchesFamily(registration.Family, state))
            throw new ArgumentException("Owned family requires its exact supported canonical body state.", nameof(registration));
        _origins.Register(registration.EntityId, registration.Family, key);
    }

    public TimberbornOwnedConsequenceBatchResult Consume(uint tick, ReadOnlySpan<CellDelta> deltas)
    {
        if (_consuming) throw new InvalidOperationException("Owned consequence delivery cannot reenter.");
        _guard.ThrowIfSaveUnsafe();
        _consuming = true;
        try
        {
            var origins = _origins.Resolve(deltas);
            var batch = _guard.CaptureAtRest(() => PrepareDelivery(origins));
            TimberbornOwnedConsequenceBatchResult result = default;
            _guard.TransferInventory(() => result = ApplyDelivery(tick, batch));
            return result;
        }
        finally { _consuming = false; }
    }

    private PreparedDelivery PrepareDelivery(TimberbornOwnedBurnBatch batch)
    {
        // Native presence and inventory callbacks can replace a registration
        // even when its key survives. No damage may use a mixed ledger.
        var revision = _damage.CurrentDamageRevision;
        var live = SelectLiveOwners(batch.Decisions, out int missing, out int structures);
        // Passive restrictions apply to each transition, including later slots of a checked owner.
        if (Array.Exists(live, static item => item.Family == NativeBurnTargetFamily.Passive &&
            (item.Decision.OldFuel != 0 || item.Decision.NewFuel != 0 || item.Decision.WasBurning || item.Decision.IsBurning)))
            throw new InvalidOperationException("Passive native material cannot deliver combustion or fuel transitions.");
        var inventory = live.Where(HasInventoryEffects).ToArray();
        _storage.Preflight(inventory);
        if (!ReferenceEquals(revision, _damage.CurrentDamageRevision))
            throw new InvalidOperationException("Damage changed during owned consequence preflight.");
        return new(batch.UnownedCount, batch.ReplaySuppressedCount, missing, structures, live, inventory);
    }

    // Origin resolution gives every slot of one entity the same family and key.
    // Validate that owner once, even for zero loss. Most batches keep their array.
    private TimberbornOwnedBurnDecision[] SelectLiveOwners(TimberbornOwnedBurnDecision[] decisions,
        out int missing, out int structures)
    {
        var seen = new HashSet<Guid>();
        HashSet<Guid>? absent = null;
        structures = 0;
        foreach (ref readonly var item in decisions.AsSpan())
        {
            if (!seen.Add(item.EntityId)) continue;
            if (!_bodies.IsLive(item.EntityId))
            {
                (absent ??= new()).Add(item.EntityId);
                continue;
            }
            if (_origins.IsRetired(item.EntityId) || !_damage.TryGetState(item.TargetKey, out var state) ||
                !MatchesFamily(item.Family, state))
                throw new InvalidOperationException("A live owned body lost its supported canonical registration after preflight.");
            if (item.Family is NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile) structures++;
        }
        missing = absent?.Count ?? 0;
        return absent is null ? decisions : decisions.Where(item => !absent.Contains(item.EntityId)).ToArray();
    }

    private TimberbornOwnedConsequenceBatchResult ApplyDelivery(uint tick, PreparedDelivery batch)
    {
        var live = batch.Live;
        // A wetness or heat delta can touch thousands of plants without changing
        // natural history. Keep the cache invalid through every callback and on
        // failure. Damage and storage credit are checked on the next read.
        var previous = _planningHistory;
        _planningHistory = null;
        var treeReceipts = _trees.PresentationReceipts;
        var cropReceipts = _crops.PresentationReceipts;
        // A log pile spends inventory only. Most batches contain no piles
        // and can use the preflighted decisions directly for body damage.
        var bodies = Array.Exists(live, static item => item.IsHarvestedStock)
            ? Array.FindAll(live, static item => !item.IsHarvestedStock)
            : live;
        var damage = _damage.ApplyOwnedDamage(tick, bodies, batch.ReplaySuppressedCount);
        var trees = _trees.ApplyOwnedConsequences(tick, bodies.Where(item => item.Family == NativeBurnTargetFamily.Tree));
        var crops = _crops.ApplyOwnedConsequences(tick, bodies.Where(item => item.Family == NativeBurnTargetFamily.Crop));
        var storage = _storage.ApplyOwnedConsequences(tick, batch.Inventory);
        if (trees.YieldLost == 0 && crops.YieldLost == 0 &&
            treeReceipts == _trees.PresentationReceipts && cropReceipts == _crops.PresentationReceipts)
            _planningHistory = previous;
        return new(batch.UnownedCount, batch.NotLiveOwners, damage, trees, crops, storage,
            batch.Structures, Capabilities) { BuildingIgnitions = BuildingIgnitions(live) };
    }

    // Use the exact, preflighted owner of the transition. A fire may have
    // removed the building from the map by the time the warning is shown.
    private static List<int>? BuildingIgnitions(TimberbornOwnedBurnDecision[] live)
    {
        List<int>? cells = null;
        foreach (var item in live)
        {
            if (item.Family is not (NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile) ||
                !item.Decision.StartedBurning || item.Decision.NewFuel == 0) continue;
            (cells ??= new()).Add(item.Decision.CellIndex);
        }
        return cells;
    }

    private static bool HasInventoryEffects(TimberbornOwnedBurnDecision item) => item.IsHarvestedStock ||
        item.Family is NativeBurnTargetFamily.Stockpile or NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.RecoveredStock;

    private TimberbornOwnedStorageRegistration? StorageOwner(TimberbornOwnedBurnDecision item)
    {
        if (_nativeDefinitions?.HasInventoryDeclarations != true) return null;
        var witness = _nativeDefinitions.Get(item.EntityId);
        var owner = TimberbornOwnedStorageRegistration.FromWitness(witness);
        if (witness.Family != item.Family || owner.TargetKey != item.TargetKey)
            throw new InvalidOperationException("Original inventory witness differs from canonical body identity.");
        return owner;
    }

    private sealed record PreparedDelivery(int UnownedCount, int ReplaySuppressedCount, int NotLiveOwners,
        int Structures, TimberbornOwnedBurnDecision[] Live, TimberbornOwnedBurnDecision[] Inventory);

    private static bool MatchesFamily(NativeBurnTargetFamily family, TimberbornBurnDamageTargetState state) => family switch
    {
        NativeBurnTargetFamily.Brush => state.TargetKind == TimberbornBurnDamageTargetKind.Brush &&
            state.MaterialKind == TimberbornBurnMaterialKind.Organic && state.DamageCapacity == TimberbornBrush.Profile.DamageCapacity &&
            state.FuelValue == TimberbornBrush.Profile.FuelValue && state.Flammability == TimberbornBrush.Profile.Flammability,
        NativeBurnTargetFamily.Tree => TimberbornTreeBurnTargetClassifier.IsTreeOrCuttable(state),
        NativeBurnTargetFamily.Crop => TimberbornCropBurnTargetClassifier.IsCropOrHarvestable(state),
        NativeBurnTargetFamily.Stockpile => state.TargetKind == TimberbornBurnDamageTargetKind.Structure,
        NativeBurnTargetFamily.Structure => state.TargetKind == TimberbornBurnDamageTargetKind.Structure,
        NativeBurnTargetFamily.RecoveredStock => state.TargetKind == TimberbornBurnDamageTargetKind.Storage &&
            state.MaterialKind == TimberbornBurnMaterialKind.NonBurnable && state.DamageCapacity == 0 &&
            state.FuelValue == 0 && state.Flammability == 0 && state.DamageTaken == 0,
        NativeBurnTargetFamily.Passive => state.TargetKind is TimberbornBurnDamageTargetKind.Unknown or
            TimberbornBurnDamageTargetKind.Infrastructure or TimberbornBurnDamageTargetKind.Storage &&
            state.MaterialKind == TimberbornBurnMaterialKind.NonBurnable && state.DamageCapacity == 0 &&
            state.FuelValue == 0 && state.Flammability == 0 && state.DamageTaken == 0,
        _ => false, // No SelectedCrop alias or unmigrated owner family may silently fall back.
    };
}
