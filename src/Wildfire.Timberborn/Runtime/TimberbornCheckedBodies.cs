using Timberborn.TemplateSystem;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // A late mismatch may force a rebuild after thousands of successful reads.
    // Carry just this synchronous dispatch's checked prefix into the fallback.
    // A new scope, full audit or independent capture always starts empty.
    private sealed partial class CheckedBodies
    {
        private readonly TimberbornInitialWorldProjectionProvider _provider;
        private readonly NativeProjection _previous;
        private BodyCheck[] _bodies;
        private int _count;

        internal CheckedBodies(TimberbornInitialWorldProjectionProvider provider, NativeProjection previous)
        {
            _provider = provider;
            _previous = previous;
            _bodies = previous.Bodies;
        }

        // Even refreshed bodies use the original world's checked declarations.
        private TimberbornInventoryDeclarationCapture Declarations => _previous.World.InventoryDeclarations!;

        internal BindingChecks? CheckCurrent() => CheckBindings(_previous.ReadOrder, Declarations);

        internal bool TryRecordBinding(int index, BindingChecks? bindings)
        {
            var match = bindings?.Accepted(index) ?? BindingMatch.None;
            if (!MatchesBinding(_bodies[index], match)) return false;
            Record(null, match);
            return true;
        }

        // Only diagnostic builds supply these observers.
        partial void CountConfirmedName(BindingMatch match);
        partial void CountPlantPair();
        partial void VerifyParallelBinding(BodyCheck check, BindingMatch match);
        partial void VerifyPlantName(BodyCheck check);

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
        private bool MatchesBinding(BodyCheck check, BindingMatch match)
        {
#if WILDFIRE_STREAM_PLANTS
            // Both refresh and rebuild must visit every subscription in this trial.
            return false;
#else
            VerifyParallelBinding(check, match);
            if (match == BindingMatch.None && !MatchesSerially(check)) return false;
            CountConfirmedName(match);
            return true;
#endif
        }

        private bool MatchesSerially(BodyCheck check)
        {
            var identity = check.Identity;
            if (!identity.Ordinary || check.Facts.Plant is not { Template: { } template } plant ||
                !identity.Registered(_provider._entities) || !identity.Finished) return false;
            if (!_provider.MatchesBody(check.Entity, check.Block, check.Facts, check.Facts.Body.SpecId) ||
                !template.Matches(plant))
                return false;
            VerifyPlantName(check);
            return true;
        }

        // A rebuild may keep an individual pairing after confirming its
        // owner, facts and declaration. The token never leaves this walk.
        internal PlantReadToken Pairing { get; } = new();

        internal void Record(BodyCheck[]? refreshed, BindingMatch match = BindingMatch.None)
        {
            if (refreshed is not null) _bodies = refreshed;
            int index = _previous.ReadOrder[_count++];
            // Only a joined lifecycle reading can skip the serial plant check.
            if (!HasStagedLifecycle(match))
            {
                var check = _bodies[index];
                var facts = check.Facts;
                if (facts.Plant is not { } plant) return;
                plant.ReadState(check.Entity, facts.Body, Declarations.Rows[index], check.Reason, Pairing);
            }
            CountPlantPair();
        }
    }
}
