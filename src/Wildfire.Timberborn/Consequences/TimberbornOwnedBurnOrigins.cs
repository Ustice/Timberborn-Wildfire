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
    private readonly Dictionary<Guid, Binding> _bindings = new();
    private IReadOnlyList<OwnedConsequenceOwner>? _restoredOwners;
    private OwnedConsequenceOwner[]? _structures;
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

    // The sealed snapshot owns canonical, unique keys derived from each Guid and
    // family. Only live registrations with a caller-supplied key need to rebuild it.
    internal void Restore(TimberbornOwnedConsequenceSnapshot history, ITimberbornOwnedBodyLiveness bodies)
    {
        if (_bindings.Count != 0) throw new InvalidOperationException("Origin restore requires an empty registry.");
        _bindings.EnsureCapacity(history.Owners.Count);
        foreach (var owner in history.Owners)
        {
            if (owner.Retention == OwnedBodyRetention.RetiredNativeOwner &&
                bodies.ObservePresence(owner.EntityId) != TimberbornOwnedBodyPresence.Absent)
                throw new ArgumentException("A retired saved owner cannot authorize a remaining native registry entry.");
            _bindings.Add(owner.EntityId, new(owner.TargetKey, owner.Family, owner.Retention));
        }
        _restoredOwners = history.Owners;
    }

    internal void Register(Guid entityId, NativeBurnTargetFamily family, TimberbornBurnDamageTargetKey key)
    {
        if (!string.Equals(TimberbornBurnDamageIdentity.ForEntity(entityId, family), key.StableId, StringComparison.Ordinal))
            throw new ArgumentException("Owned consequence registration requires its exact native Guid/family key.", nameof(key));
        var next = new Binding(key, family, OwnedBodyRetention.RetainedBody);
        if (_bindings.TryGetValue(entityId, out var previous) && previous != next)
            throw new ArgumentException("One native owner cannot change its canonical family or resurrect a retired body.", nameof(entityId));
        _restoredOwners = null;
        _structures = null;
        _bindings[entityId] = next; // Kept when an entity dies: old origins must never select replacement owners.
    }

    internal OwnedConsequenceOwner[] Capture(TimberbornBurnDamageService damage) => _bindings.Select(pair =>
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
        if (owners.Count != _bindings.Count) return false;
        foreach (var owner in owners)
        {
            if (!_bindings.TryGetValue(owner.EntityId, out var binding) ||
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
            // The shared immutable list already has canonical Guid order.
            // Presence covered every owner. Only retained structures need a
            // fresh damage and heat reading to decide workplace access.
            _structures ??= snapshot.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody &&
                owner.Family is NativeBurnTargetFamily.Structure or NativeBurnTargetFamily.Stockpile).ToArray();
            foreach (var owner in _structures)
            {
                if (!damage.TryGetState(owner.TargetKey, out var state))
                    throw new InvalidOperationException("Retained structure lost its canonical damage state.");
                result.Add(new(owner.EntityId, state.DamageTaken > 0, dangerous.Contains(_origins.TargetIdFor(owner.EntityId))));
            }
            return;
        }

        bool ordered = true;
        foreach (var pair in _bindings)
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

    internal bool IsRetired(Guid entityId) => _bindings[entityId].Retention == OwnedBodyRetention.RetiredNativeOwner;

    internal bool PreflightRetirement(Guid entityId, TimberbornBurnDamageService damage)
    {
        if (!_bindings.TryGetValue(entityId, out var binding)) throw new ArgumentException("Cannot retire an unknown native owner.", nameof(entityId));
        ValidateBodyState(binding, damage);
        return binding.Retention == OwnedBodyRetention.RetainedBody;
    }

    // Caller owns the same resource guard as native consequences/save and has proven exact registry absence.
    internal void CommitRetirement(Guid entityId, TimberbornBurnDamageService damage)
    {
        var binding = _bindings[entityId];
        _origins.Reconcile(Array.Empty<TimberbornMaterialProjection>(), new[] { entityId });
        if (!damage.RemoveTarget(binding.Key)) throw new InvalidOperationException("Retiring body state disappeared after preflight.");
        _restoredOwners = null;
        _structures = null;
        _bindings[entityId] = binding with { Retention = OwnedBodyRetention.RetiredNativeOwner };
        ValidateBodyState(_bindings[entityId], damage); // RemoveTarget observers may have reinserted a body.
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
            if (!_bindings.TryGetValue(id, out var binding))
                throw new NotSupportedException($"Native material origin {id:D} is not registered for owned consequences.");
            if (!transitions.Accept(delta)) continue;
            uint generation = _origins.GetMaterialGeneration(decision.TargetId, decision.SlotId);
            if (generation != 0 && (binding.Family != NativeBurnTargetFamily.Tree || generation != TimberbornOwnedRemnantValidation.HarvestedStockGeneration))
                throw new NotSupportedException("Material generation has no native consequence route.");
            resolved.Add(new TimberbornOwnedBurnDecision(decision, id, binding.Key, binding.Family, generation));
        }
        return new TimberbornOwnedBurnBatch(unowned, transitions.ReplaySuppressedCount, resolved.ToArray());
    }
    private readonly record struct Binding(TimberbornBurnDamageTargetKey Key, NativeBurnTargetFamily Family, OwnedBodyRetention Retention);
}
