using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // A late mismatch may force a rebuild after thousands of successful reads.
    // Carry just this synchronous dispatch's checked prefix into the fallback.
    // A new scope, full audit or independent capture always starts empty.
    private sealed partial class CheckedBodies
    {
        private readonly int[] _order;
        private readonly TimberbornInventoryDeclarationCapture _declarations;
        private BodyCheck[] _bodies;
        private int _count;
        private NativeBodyAlignment? _alignment;
        private BindingChecks? _rebuildBindings;

        internal BindingChecks? CheckCurrent(TimberbornInitialWorldProjectionProvider provider, NativeProjection projection) =>
            CheckBindings(provider, projection, projection.Bodies.Length, _declarations);

        internal bool TryRecordBinding(TimberbornInitialWorldProjectionProvider provider, int index, BindingChecks? bindings)
        {
#if WILDFIRE_STREAM_PLANTS
            // The notification experiment must visit every subscription.
            return false;
#else
            var match = bindings?.Accepted(index) ?? BindingMatch.None;
            if (!MatchesBinding(provider, _bodies[index], match)) return false;
            Record(null, match);
            return true;
#endif
        }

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
            // Only visit entities still present at the same positions. The
            // registry also contains beavers, exclusions and other non-bodies.
            // Translate the verified prefix into material slots in native order.
            var previous = projection.Entities;
            int limit = previous.CommonPrefixLength(provider._entities.Entities);
            int count = 0;
            for (int i = 0; i < limit && count < _order.Length; i++)
                if (ReferenceEquals(previous.Items[i], _bodies[_order[count]].Entity)) count++;
            _rebuildBindings = CheckBindings(provider, projection, count, retainedDeclarations: null);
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

        internal BodyCheck[] PreviousOrder => _bodies;

        // Only diagnostic builds supply these observers.
        partial void CountConfirmedName(BindingMatch match);
        partial void CountPlantPair();
        partial void CountRebuildPair(BindingMatch match);
        partial void CountAlignedBody(bool retained);

        internal string? ConfirmName(BlockIdentity identity, string? name)
        {
            if (name is null || !identity.Ordinary ||
                !identity.Entity.TryGetComponent<TemplateSpec>(out var template) ||
                !TimberbornMaterialName.MatchesTemplate(name, template.TemplateName)) return null;
            CountConfirmedName(BindingMatch.None);
            return name;
        }

        // A missed simple binding must go through ordinary admission. Serial
        // plant checks can still use the standing plant's saved template.
        private bool MatchesBinding(TimberbornInitialWorldProjectionProvider provider, BodyCheck check, BindingMatch match)
        {
#if WILDFIRE_VERIFY_PROJECTION
            if (match == BindingMatch.Simple)
            {
                if (!provider.MatchesLiveBody(check))
                    throw new InvalidOperationException("Parallel simple body differs from the complete native reading.");
            }
            else if (match != BindingMatch.None && !MatchesSerially(provider, check))
                throw new InvalidOperationException("Parallel plant comparison differs from the complete native reading.");
#endif
            if (match == BindingMatch.None && !MatchesSerially(provider, check)) return false;
            CountConfirmedName(match);
            return true;
        }

        private static bool MatchesSerially(TimberbornInitialWorldProjectionProvider provider, BodyCheck check)
        {
            var identity = check.Identity;
            if (!identity.Ordinary || check.Facts.Plant is not { Template: { } template } plant ||
                !identity.Registered(provider._entities) || !identity.Finished) return false;
            if (!provider.MatchesBody(check.Entity, check.Block, check.Facts, check.Facts.Body.SpecId) ||
                !template.Matches(plant))
                return false;
#if WILDFIRE_VERIFY_PROJECTION
            if (!identity.Matches(provider._entities, out var name) || name != check.Facts.Body.SpecId)
                throw new InvalidOperationException("Matched plant differs from independent native admission.");
#endif
            return true;
        }

        // A rebuild may keep an individual pairing after confirming its
        // owner, facts and declaration. The token never leaves this walk.
        internal PlantReadToken Pairing { get; } = new();

        internal CheckedBodies(NativeProjection projection)
        {
            _order = projection.ReadOrder;
            // RefreshBodies retains the original, checked role objects even
            // when a new capture contains equal declarations.
            _declarations = projection.World.InventoryDeclarations!;
            _bodies = projection.Bodies;
        }

        internal void Record(BodyCheck[]? refreshed, BindingMatch match = BindingMatch.None)
        {
            if (refreshed is not null) _bodies = refreshed;
            int index = _order[_count++];
            // Only a joined lifecycle reading can skip the serial plant check.
            if (!HasStagedLifecycle(match))
            {
                var check = _bodies[index];
                var facts = check.Facts;
                if (facts.Plant is not { } plant) return;
                plant.ReadState(check.Entity, facts.Body, _declarations.Rows[index], check.Reason, Pairing);
            }
            CountPlantPair();
        }

        internal void Discard()
        {
            _count = 0;
            _rebuildBindings = null;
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

        internal BodyCheck? Check(TimberbornInitialWorldProjectionProvider provider, int index, EntityComponent entity)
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
    }
}
