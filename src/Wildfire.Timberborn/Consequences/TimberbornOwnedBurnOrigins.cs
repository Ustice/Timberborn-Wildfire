using Wildfire.Core;

namespace Wildfire.Timberborn.Consequences;

internal readonly record struct TimberbornOwnedBurnDecision(TimberbornFireCellDeltaDecision Decision,
    Guid EntityId, TimberbornBurnDamageTargetKey TargetKey, NativeBurnTargetFamily Family, uint MaterialGeneration = 0)
{
    internal bool IsHarvestedStock => Family == NativeBurnTargetFamily.Tree && MaterialGeneration == TimberbornOwnedRemnantValidation.HarvestedStockGeneration;
}
internal sealed record TimberbornOwnedBurnBatch(int UnownedCount, int ReplaySuppressedCount, TimberbornOwnedBurnDecision[] Decisions);

/// <summary>One canonical body identity per Guid; validates an entire delta batch before any family effects.</summary>
internal sealed class TimberbornOwnedBurnOrigins
{
    private TimberbornNativeMaterialRegistry _origins;
    private Dictionary<Guid, Binding>? _bindings;
    private IReadOnlyList<OwnedConsequenceOwner>? _restoredOwners;
    private RetainedStructures? _structures;
    internal TimberbornOwnedBurnOrigins(TimberbornNativeMaterialRegistry origins) =>
        _origins = origins ?? throw new ArgumentNullException(nameof(origins));

    // A local stock or baseline update preserves the exact immutable binding
    // snapshot. Retirement must edit the newly published projection.
    internal void FollowProjection(TimberbornNativeMaterialRegistry current, TimberbornNativeMaterialRegistry next)
    {
        if (!ReferenceEquals(_origins, current) || current.Grid != next.Grid ||
            !ReferenceEquals(current.CaptureBindings(), next.CaptureBindings()))
            throw new InvalidOperationException("Local material refresh changed origin bindings.");
        _origins = next;
    }

    // The snapshot already guarantees canonical, unique owners. Keep checking
    // retirement immediately, even if no owned delta ever needs a lookup.
    internal void Restore(TimberbornOwnedConsequenceSnapshot history, ITimberbornOwnedBodyLiveness bodies)
    {
        if (_bindings is { Count: > 0 } || _restoredOwners is { Count: > 0 })
            throw new InvalidOperationException("Origin restore requires an empty registry.");
        foreach (var owner in history.OwnerRows)
            if (owner.Retention == OwnedBodyRetention.RetiredNativeOwner &&
                bodies.ObservePresence(owner.EntityId) != TimberbornOwnedBodyPresence.Absent)
                throw new ArgumentException("A retired saved owner cannot authorize a remaining native registry entry.");
        _bindings = null;
        _restoredOwners = history.Owners;
    }

    // Quiet native steps use the ordered rows for accounting and closure.
    // Build the mutable index only for dense batches, edits or independent checks.
    private Dictionary<Guid, Binding> Bindings => _bindings ??= IndexOwners(_restoredOwners);

    private static Dictionary<Guid, Binding> IndexOwners(IReadOnlyList<OwnedConsequenceOwner>? owners)
    {
        if (owners is null) return new();
        var result = new Dictionary<Guid, Binding>(owners.Count);
        foreach (var owner in owners)
            result.Add(owner.EntityId, new(owner));
        return result;
    }

    internal void Register(Guid entityId, NativeBurnTargetFamily family, TimberbornBurnDamageTargetKey key)
    {
        if (!string.Equals(TimberbornBurnDamageIdentity.ForEntity(entityId, family), key.StableId, StringComparison.Ordinal))
            throw new ArgumentException("Owned consequence registration requires its exact native Guid/family key.", nameof(key));
        var next = new Binding(key, family, OwnedBodyRetention.RetainedBody);
        var bindings = Bindings;
        if (bindings.TryGetValue(entityId, out var previous) && previous != next)
            throw new ArgumentException("One native owner cannot change its canonical family or resurrect a retired body.", nameof(entityId));
        _restoredOwners = null;
        _structures = null;
        bindings[entityId] = next; // Kept when an entity dies: old origins must never select replacement owners.
    }

    internal OwnedConsequenceOwner[] Capture(TimberbornBurnDamageService damage) => Bindings.Select(pair =>
    {
        ValidateBodyState(pair.Value, damage);
        return new OwnedConsequenceOwner(pair.Key, pair.Value.Family, pair.Value.Retention,
            pair.Value.Retention == OwnedBodyRetention.RetainedBody ? damage.CaptureOwnedProfile(pair.Value.Key) : null);
    }).ToArray();

    // Damage totals are captured separately every step. Recheck the actual accounting
    // inputs here because external registrations may change without a fire delivery.
    internal bool MatchesAccounting(IReadOnlyList<OwnedConsequenceOwner> owners, TimberbornBurnDamageService damage)
    {
        if (ReferenceEquals(owners, _restoredOwners) && damage.HasRestoredAccounting(owners))
        {
#if WILDFIRE_VERIFY_PROJECTION
            if (!CheckAccounting(owners, damage))
                throw new InvalidOperationException("Restored accounting disagrees with live registrations.");
#endif
            return true;
        }
        return CheckAccounting(owners, damage);
    }

    private bool CheckAccounting(IReadOnlyList<OwnedConsequenceOwner> owners, TimberbornBurnDamageService damage)
    {
        var bindings = Bindings;
        if (owners.Count != bindings.Count) return false;
        foreach (var owner in owners)
        {
            if (!bindings.TryGetValue(owner.EntityId, out var binding) ||
                owner.Family != binding.Family || owner.Retention != binding.Retention) return false;
            ValidateBodyState(binding, damage);
            if (owner.Retention == OwnedBodyRetention.RetainedBody &&
                !ReferenceEquals(owner.Profile, damage.CaptureOwnedProfile(binding.Key))) return false;
        }
        return true;
    }

    // Every owner still has to pass the native presence and retention checks.
    // Closure only consumes structure damage and heat. Natural progress, credits
    // and serialized definitions belong to lifecycle and save capture.
    internal void CaptureClosures(
        TimberbornBurnDamageService damage, ITimberbornOwnedBodyLiveness bodies,
        bool witnessed, HashSet<uint> dangerous, List<TimberbornOwnedStructureClosure> result, bool settled)
    {
        if (result.Count != 0) throw new InvalidOperationException("Closure buffer must start empty.");
        // The native presence check only reads the registry. An independent
        // reader may call back into damage, so reread after that callback.
        bool recheck = witnessed && bodies is not TimberbornOwnedBodyLiveness;
        // Registration and retirement invalidate this exact list. With custom
        // readers, preserve the original order of callbacks and damage checks.
        if (settled && witnessed && bodies is TimberbornOwnedBodyLiveness native &&
            _restoredOwners is { } snapshot && damage.HasRestoredAccounting(snapshot) && native.TryCheckRegistered(snapshot))
        {
            _structures ??= new(snapshot, _origins);
            _structures.Capture(damage, dangerous, result);
            return;
        }

        bool ordered = true;
        foreach (var pair in Bindings)
        {
            var id = pair.Key;
            var binding = pair.Value;
            // A matched registration already establishes which owners have a
            // damage entry. Only buildings and stockpiles consume its value here.
            // Recheck the association each time because a presence callback can
            // replace the damage map. Every owner still needs live presence.
            bool structure = binding.Family is NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile;
            bool registered = _restoredOwners is { } owners && damage.HasRestoredAccounting(owners);
            var state = structure || !registered ? ValidateBodyState(binding, damage) : null;
#if WILDFIRE_VERIFY_PROJECTION
            if (!structure && registered) ValidateBodyState(binding, damage);
#endif
            if (binding.Retention == OwnedBodyRetention.RetiredNativeOwner)
            {
                if (bodies.ObservePresence(id) != TimberbornOwnedBodyPresence.Absent)
                    throw new InvalidOperationException("Retired owner is still present during closure.");
                continue;
            }
            if (witnessed && bodies.ObservePresence(id) != TimberbornOwnedBodyPresence.Live)
                throw new InvalidOperationException("Retained owner disappeared before closure.");
            if (!structure) continue;
            if (recheck) state = ValidateBodyState(binding, damage);
            if (state is null) throw new InvalidOperationException("Retained structure lost its canonical damage state.");
            if (ordered && result.Count > 0 && result[^1].EntityId.CompareTo(id) > 0) ordered = false;
            result.Add(new(id, state.DamageTaken > 0, dangerous.Contains(_origins.TargetIdFor(id))));
        }
        if (!ordered) result.Sort(static (a, b) => a.EntityId.CompareTo(b.EntityId));
    }

    // Sparse heat and water changes often touch only a few of thousands of owners.
    // Budget two binary searches per delta (resolution and live preflight), about
    // 16 comparisons each. Dense deliveries and subsequent reads share an index.
    private Binding? Find(Guid id, int batchSize)
    {
        if (_bindings is null && _restoredOwners is { } owners && batchSize <= owners.Count / 32)
        {
            var owner = NativeFieldOrder.Find(owners, id, static row => row.EntityId);
            return owner is null ? null : new Binding(owner);
        }
        return Bindings.TryGetValue(id, out var binding) ? binding : null;
    }

    internal bool IsRetired(Guid entityId) =>
        (Find(entityId, 1) ?? throw new KeyNotFoundException()).Retention == OwnedBodyRetention.RetiredNativeOwner;

    internal bool PreflightRetirement(Guid entityId, TimberbornBurnDamageService damage)
    {
        if (!Bindings.TryGetValue(entityId, out var binding)) throw new ArgumentException("Cannot retire an unknown native owner.", nameof(entityId));
        ValidateBodyState(binding, damage);
        return binding.Retention == OwnedBodyRetention.RetainedBody;
    }

    // Caller owns the same resource guard as native consequences/save and has proven exact registry absence.
    internal void CommitRetirement(Guid entityId, TimberbornBurnDamageService damage)
    {
        var bindings = Bindings;
        var binding = bindings[entityId];
        _origins.Reconcile(Array.Empty<TimberbornMaterialProjection>(), new[] { entityId });
        if (!damage.RemoveTarget(binding.Key)) throw new InvalidOperationException("Retiring body state disappeared after preflight.");
        _restoredOwners = null;
        _structures = null;
        bindings[entityId] = binding with { Retention = OwnedBodyRetention.RetiredNativeOwner };
        ValidateBodyState(bindings[entityId], damage); // RemoveTarget observers may have reinserted a body.
    }

    private static TimberbornBurnDamageTargetState? ValidateBodyState(Binding binding, TimberbornBurnDamageService damage)
    {
        bool hasBody = damage.TryGetState(binding.Key, out var state);
        if (hasBody != (binding.Retention == OwnedBodyRetention.RetainedBody))
            throw new InvalidOperationException("Canonical owner retention disagrees with its body state; explicit retirement is required.");
        return state;
    }

    internal TimberbornOwnedBurnBatch Resolve(ReadOnlySpan<CellDelta> deltas)
    {
        var resolved = new List<TimberbornOwnedBurnDecision>();
        int unowned = 0;
        var transitions = new TimberbornOwnedTransitionNormalizer();
        foreach (var delta in deltas)
        {
            _origins.ValidateOriginCellIndex(delta.CellIndex);
            var decision = TimberbornFireCellDeltaDecision.FromDelta(delta);
            if (decision.TargetId == 0)
            {
                if (decision.SlotId != 0) throw new InvalidOperationException("Material origin has a slot without a target.");
                unowned++; continue;
            }
            if (decision.SlotId == 0)
                throw new NotSupportedException("Owned consequences require originating SlotId; legacy provenance is unavailable.");
            if (!_origins.TryResolveOrigin(decision.TargetId, out Guid id))
                throw new InvalidOperationException($"Unknown material origin {decision.TargetId}; native consequences require reconciliation.");
            if (!_origins.IsSlotBound(decision.TargetId, decision.SlotId))
                throw new InvalidOperationException("Material origin slot has no retained native footprint binding.");
            if (Find(id, deltas.Length) is not { } binding)
                throw new NotSupportedException($"Native material origin {id:D} is not registered for owned consequences.");
            if (!transitions.Accept(delta)) continue;
            uint generation = _origins.GetMaterialGeneration(decision.TargetId, decision.SlotId);
            bool supported = binding.Family switch
            {
                // A water or heat edit can precede the first brush handoff.
                NativeBurnTargetFamily.Brush => generation == TimberbornBrush.Generation ||
                    generation == 0 && decision is { OldFuel: 0, NewFuel: 0, WasBurning: false, IsBurning: false },
                NativeBurnTargetFamily.Tree => generation is 0 or TimberbornOwnedRemnantValidation.HarvestedStockGeneration,
                _ => generation == 0,
            };
            if (!supported)
                throw new NotSupportedException("Material generation has no native consequence route.");
            resolved.Add(new TimberbornOwnedBurnDecision(decision, id, binding.Key, binding.Family, generation));
        }
        return new TimberbornOwnedBurnBatch(unowned, transitions.ReplaySuppressedCount, resolved.ToArray());
    }
    private readonly record struct Binding(TimberbornBurnDamageTargetKey Key, NativeBurnTargetFamily Family, OwnedBodyRetention Retention)
    {
        internal Binding(OwnedConsequenceOwner owner) : this(owner.TargetKey, owner.Family, owner.Retention) { }
    }
}
