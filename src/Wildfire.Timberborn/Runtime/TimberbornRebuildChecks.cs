using Timberborn.EntitySystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // A rebuild can start with a changed member list or a late failure
    // during refresh. Only this part of the walk can carry evidence from
    // the old positions into a new projection.
    private sealed partial class CheckedBodies
    {
        private NativeBodyAlignment? _alignment;
        private BindingChecks? _rebuildBindings;

        internal BodyCheck[] PreviousOrder => _bodies;

        partial void CountRebuildPair(BindingMatch match);
        partial void CountAlignedBody(bool retained);

        // After a late mismatch, accept the workers' checks only if the
        // complete native list and the Guid registry still match this walk.
        internal void RetainForRebuild(TimberbornInitialWorldProjectionProvider provider,
            NativeProjection projection, BindingChecks checks)
        {
            if (provider.SameMembers(projection) &&
                checks.Registry.Matches(NativeRegistryRevision.Capture(provider._entities)))
                _rebuildBindings = checks;
            else Discard();
        }

        internal void CheckBeforeRebuild(TimberbornInitialWorldProjectionProvider provider, NativeProjection projection)
        {
            var members = projection.Entities;
            int shared = members.CommonPrefixLength(provider._entities.Entities);
            int count = NativeBodyAlignment.CountLeadingBodies(members.Items.AsSpan(0, shared),
                _order, _bodies, static body => body.Entity);
            _rebuildBindings = CheckBindings(provider, projection, count, retainedDeclarations: null);
        }

        internal void Discard()
        {
            _count = 0;
            _rebuildBindings = null;
        }

        internal BodyCheck? CheckForRebuild(TimberbornInitialWorldProjectionProvider provider, int index, EntityComponent entity)
        {
            _alignment ??= new(_order);
            int slot = _alignment.Find(index, _bodies, entity, static body => body.Entity);
            if (slot < 0) return null;
            var prior = _bodies[slot];
            if (!prior.Identity.Ordinary) return null;
            bool retained = prior.NativeIndex < _count;
            // Outside the prefix already read in this dispatch, position
            // is only a hint. Even a watched plant must still match.
            bool matched = retained ? StillBound(provider, prior, slot, entity) : Recheck(provider, prior, slot);
            if (!matched) return null;
            _alignment.Confirm(index, slot);
            CountAlignedBody(retained);
            return prior.MatchedAtCapture && prior.NativeIndex == index
                ? prior : prior with { MatchedAtCapture = true, NativeIndex = index };
        }

        private bool Recheck(TimberbornInitialWorldProjectionProvider provider, BodyCheck prior, int index)
        {
#if !WILDFIRE_STREAM_PLANTS
            var match = _rebuildBindings?.Accepted(index) ?? BindingMatch.None;
            if (MatchesBinding(provider, prior, match)) return true;
#endif
            return prior.Identity.Matches(provider._entities, out var specId, this, prior.Facts.Body.SpecId) &&
                provider.MatchesRetainedBody(prior, index, specId, rechecking: true);
        }

        private bool StillBound(TimberbornInitialWorldProjectionProvider provider, BodyCheck prior,
            int slot, EntityComponent entity)
        {
            if (_rebuildBindings is null || _rebuildBindings.Accepted(slot) == BindingMatch.None)
                return prior.Identity.StillBound(entity);
#if WILDFIRE_VERIFY_PROJECTION
            if (!prior.Identity.StillBound(entity) ||
                !ReferenceEquals(provider._entities.GetEntity(prior.Identity.Id), entity))
                throw new InvalidOperationException("Checked owner changed before native fallback.");
            VerifiedFallbacks++;
#endif
            return true;
        }

        // A shifted owner can still be registered even when we need a new
        // plant reading. Resolve the old slot once for both decisions.
        internal bool TryResolveLifecycle(BodyCheck check, out PlantReadToken? pairing)
        {
            pairing = null;
            if (ResolvedSlot(check) is not int slot) return false;
            var match = _rebuildBindings?.RebuiltLifecycle(slot, check.Facts.Declarations) ?? BindingMatch.None;
            if (match != BindingMatch.None)
            {
                pairing = Pairing;
                CountRebuildPair(match);
            }
            return true;
        }

        internal bool Resolved(BodyCheck check) => ResolvedSlot(check).HasValue;

        private int? ResolvedSlot(BodyCheck check)
        {
            int slot = _alignment?.ConfirmedSlot(check.NativeIndex) ?? -1;
            if (slot < 0) return null;
            var prior = _bodies[slot];
            return ReferenceEquals(prior.Entity, check.Entity) && ReferenceEquals(prior.Facts, check.Facts)
                ? slot : null;
        }
    }
}
