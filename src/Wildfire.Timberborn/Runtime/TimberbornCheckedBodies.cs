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
        private List<BodyCheck>? _harvests;
        internal PlantReadings Plants { get; }

        internal CheckedBodies(TimberbornInitialWorldProjectionProvider provider, NativeProjection previous, PlantReadings plants)
        {
            _provider = provider;
            _previous = previous;
            _bodies = previous.Bodies;
            Plants = plants;
        }

        // Even refreshed bodies use the original world's checked declarations.
        private TimberbornInventoryDeclarationCapture Declarations => _previous.World.InventoryDeclarations!;

        // A known tree can become a stump in the same native slot. Repeat
        // admission for this owner. The world still checks the replacement
        // against its footprint, yield declarations and inventory roles.
        internal BodyCheck? ReadHarvest(BodyCheck prior)
        {
            if (!prior.Identity.Ordinary || prior.Facts.Body.Shape != TimberbornInitialBodyShape.Tree) return null;
            var stump = prior.Identity with { Reason = TimberbornInitialCaptureExclusion.TreeLeftover };
            if (!stump.Matches(_provider._entities, out var name) ||
                !prior.Facts.Geometry.MatchesPlacement(stump.Block.Blocks, stump.Block.Placement) ||
                !_previous.History.WasOwned(stump.Id)) return null;
            var facts = _provider.CaptureBodyFacts(stump.Entity, stump.Block, _previous.World.Grid, out _, name);
            var check = new BodyCheck(stump, facts, UnownedRemnant: false, MatchedAtCapture: false);
            if (!HasHarvestStock(facts.Body) || !_provider.MatchesLiveBody(check)) return null;
            (_harvests ??= new()).Add(check);
            return check;
        }

        // Keep the final live check a newly admitted tree gets on a rebuild.
        internal bool HarvestsUnchanged() => _harvests is null || _harvests.TrueForAll(_provider.MatchesLiveBody);

        internal BindingChecks? CheckCurrent() => CheckBindings(_previous.ReadOrder, Declarations);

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

        // Both binding readers have finished. Standing plants already have
        // a reading for this walk. Simple bodies have no plant state to pair.
        internal bool TryRetain(int slot, BindingMatch match)
        {
            if (!MatchesBinding(slot, match)) return false;
            if (HasStagedLifecycle(match)) CountPlantPair();
            else if (match != BindingMatch.Simple) ReadPlant(slot, _bodies[slot], match);
            return true;
        }

        // A missed simple binding must go through ordinary admission. Serial
        // plant checks can still use the standing plant's saved template.
        private bool MatchesBinding(int slot, BindingMatch match)
        {
#if WILDFIRE_STREAM_PLANTS
            // Both refresh and rebuild must visit every subscription in this trial.
            return false;
#else
            VerifyParallelBinding(_bodies[slot], match);
            if (match == BindingMatch.None && !MatchesSerially(_bodies[slot])) return false;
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

        internal void ReadPlant(int index, BodyCheck check, BindingMatch match)
        {
            // A serial replacement wins even when it is no longer a plant.
            var plant = check.Facts.Plant;
            var state = plant?.ReadState(check, Declarations.Rows[index], match);
            Plants.Set(index, check.Facts.Body, state);
            if (state is not null) CountPlantPair();
        }
    }
}
