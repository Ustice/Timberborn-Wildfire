using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // A late mismatch may force a rebuild after thousands of successful reads.
    // Carry just this synchronous dispatch's checked prefix into the fallback.
    // A new scope, full audit or independent capture always starts empty.
    private sealed class CheckedBodies
    {
        private readonly int[] _order;
        private readonly TimberbornInventoryDeclarationCapture _declarations;
        private BodyCheck[] _bodies;
        private int _count;
        private NativeBodyAlignment? _alignment;
        // Only _priorBindings can authorize a read during reconstruction.
        // Hold the ordinary workers' result separately until BeforeFallback
        // has checked that it still belongs to this registry and member list.
        private BindingChecks? _priorBindings;
        private BindingChecks? _joined;

        internal void CheckCurrent(TimberbornInitialWorldProjectionProvider provider, NativeProjection projection) =>
            _joined = provider.CheckBindings(projection, Pairing);

        internal bool TryRecordBinding(TimberbornInitialWorldProjectionProvider provider, int index)
        {
#if WILDFIRE_STREAM_PLANTS
            // The notification experiment must visit every subscription.
            return false;
#else
            var match = _joined?.Accepted(index) ?? BindingMatch.None;
            if (!MatchesBinding(provider, _bodies[index], match)) return false;
            Record(null, match);
            return true;
#endif
        }

        internal void ConfirmRegistry(NativeProjection projection)
        {
            if (_joined is not null) projection.CheckedRegistry = _joined.Registry;
        }

        // A late change to a harvest or store can reject the layout after
        // both workers have already checked the other owners. Reuse those
        // checks only within this walk, with the same list and Guid registry.
        internal void BeforeFallback(TimberbornInitialWorldProjectionProvider provider, NativeProjection projection)
        {
            if (_joined is not { } checks) return;
            if (provider.SameMembers(projection) &&
                checks.Registry.Matches(NativeRegistryRevision.Capture(provider._entities)))
                _priorBindings = checks;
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
            _priorBindings = provider.CheckBindings(projection, Pairing, count);
        }

        // A harvest shifts native positions. The plant reading still belongs to
        // the old Guid slot, and only to the exact body verified by this walk.
        internal bool MatchedTree(BodyCheck check) =>
            _priorBindings is not null && ResolvedSlot(check) is int slot &&
            _priorBindings.Accepted(slot) == BindingMatch.StandingTree &&
            // The joined pass used the world's declarations. A rebuild
            // switches to the body's own, possibly distinct, role objects.
            (_joined is null || ReferenceEquals(_declarations.Rows[slot], check.Facts.Declarations));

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
        internal int Retained { get; private set; }
        internal int Rechecked { get; private set; }
#if WILDFIRE_STEP_MESSAGES
        internal BindingChecks? WorkerRead => _joined ?? _priorBindings;
#endif
        internal int PairedPlants { get; private set; }
        internal int CheckedTrees { get; private set; }
        internal int ConfirmedNames { get; private set; }
#if WILDFIRE_VERIFY_PROJECTION
        internal int CheckedSimple { get; private set; }
        internal int VerifiedFallbacks { get; private set; }
#endif

        internal string? ConfirmName(BlockIdentity identity, string? name)
        {
            if (name is null || !identity.Ordinary ||
                !identity.Entity.TryGetComponent<TemplateSpec>(out var template) ||
                !TimberbornMaterialName.MatchesTemplate(name, template.TemplateName)) return null;
            ConfirmedNames++;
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
                CheckedSimple++;
            }
            else if (match != BindingMatch.None && !MatchesSerially(provider, check))
                throw new InvalidOperationException("Parallel plant comparison differs from the complete native reading.");
#endif
            if (match == BindingMatch.None && !MatchesSerially(provider, check)) return false;
            ConfirmedNames++;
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

        // These readings belong only to a complete, verified walk of the
        // prior layout. Any fallback uses its own newly established ordering.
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
            if (match == BindingMatch.StandingTree)
            {
                // Both readers matched. Keep the staged observation.
                CheckedTrees++;
                PairedPlants++;
                return;
            }
            var check = _bodies[index];
            var facts = check.Facts;
            if (facts.Plant is not { } plant) return;
            plant.ReadState(check.Entity, facts.Body, _declarations.Rows[index], check.Reason, Pairing);
            PairedPlants++;
        }

        internal void Discard()
        {
            _count = 0;
            _priorBindings = _joined = null;
        }

        private bool Recheck(TimberbornInitialWorldProjectionProvider provider, BodyCheck prior, int index)
        {
#if !WILDFIRE_STREAM_PLANTS
            var match = _priorBindings?.Accepted(index) ?? BindingMatch.None;
            if (MatchesBinding(provider, prior, match))
            {
                if (match == BindingMatch.StandingTree) CheckedTrees++;
                return true;
            }
#endif
            return prior.Identity.Matches(provider._entities, out var specId, this, prior.Facts.Body.SpecId) &&
                provider.MatchesRetainedBody(prior, index, specId, rechecking: true);
        }

        internal BodyCheck? Check(TimberbornInitialWorldProjectionProvider provider, int index, EntityComponent entity)
        {
            _alignment ??= new(_order);
            int slot = _alignment.Find(index, _bodies, entity, static body => body.Entity);
            if (slot < 0) return null;
            var prior = _bodies[slot];
            if (!prior.Identity.Ordinary) return null;
            if (prior.NativeIndex < _count)
            {
                // Already read during this dispatch, before a late mismatch.
                if (_priorBindings is null || _priorBindings.Accepted(slot) == BindingMatch.None)
                {
                    if (!prior.Identity.StillBound(entity)) return null;
                }
#if WILDFIRE_VERIFY_PROJECTION
                else
                {
                    if (!prior.Identity.StillBound(entity) ||
                        !ReferenceEquals(provider._entities.GetEntity(prior.Identity.Id), entity))
                        throw new InvalidOperationException("Checked owner changed before native fallback.");
                    VerifiedFallbacks++;
                }
#endif
                Retained++;
            }
            else
            {
                // A new tree can change membership without moving any older plants.
                // Position is only a hint. Even a watched plant must still match.
                if (!Recheck(provider, prior, slot)) return null;
                Rechecked++;
            }
            _alignment.Confirm(index, slot);
            return prior.MatchedAtCapture && prior.NativeIndex == index
                ? prior : prior with { MatchedAtCapture = true, NativeIndex = index };
        }
    }
}
