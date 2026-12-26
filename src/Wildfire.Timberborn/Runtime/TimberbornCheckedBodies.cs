using Timberborn.TemplateSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // A late mismatch may force a rebuild after thousands of successful reads.
    // Carry just this synchronous dispatch's checked prefix into the fallback.
    // A new scope, full audit or independent capture always starts empty.
    private sealed partial class CheckedBodies
    {
        private readonly NativeBodyOrder _order;
        private readonly TimberbornInventoryDeclarationCapture _declarations;
        private BodyCheck[] _bodies;
        private int _count;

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

        // Only diagnostic builds supply these observers.
        partial void CountConfirmedName(BindingMatch match);
        partial void CountPlantPair();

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
            _order = projection.Order;
            // RefreshBodies retains the original, checked role objects even
            // when a new capture contains equal declarations.
            _declarations = projection.World.InventoryDeclarations!;
            _bodies = projection.Bodies;
        }

        internal void Record(BodyCheck[]? refreshed, BindingMatch match = BindingMatch.None)
        {
            if (refreshed is not null) _bodies = refreshed;
            int index = _order.ReadOrder[_count++];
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
    }
}
