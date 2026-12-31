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
        private int _checkedCount;
        private TimberbornOwnedRestoreObservation.StagedReadings? _rebuiltStates;

        internal (BodyCheck[], NativeBodyOrder) OrderBodies(List<BodyCheck> checks) =>
            _previous.Order.Rebuild(checks, _bodies, _alignment, BodyCheck.CompareId);

        partial void CountRebuildPair(BindingMatch match);
        partial void CountAlignedBody(bool retained);
        partial void VerifyFallbackOwner(BodyCheck prior, EntityComponent entity);

        // Keep fresh facts as candidates even if the membership changed.
        // Only a stable walk can skip rereading the completed native prefix.
        internal void RetainForRebuild(BodyCheck[] bodies, int checkedCount, BindingChecks? checks)
        {
            _bodies = bodies;
            if (checks is not null && !checks.Registry.Matches(NativeRegistryRevision.Capture(_provider._entities))) return;
            _checkedCount = checkedCount;
            _rebuildBindings = checks;
        }

        internal void CheckBeforeRebuild()
        {
            if (!SettledFieldWorker.CanReadEntities(_bodies.Length)) return;
            var slots = NativeBodyAlignment.SharedSlots(_provider._entities.Entities,
                _previous.ReadOrder, _bodies, static body => body.Entity);
            _rebuildBindings = CheckBindings(slots, retainedDeclarations: null);
        }

        internal BodyCheck? CheckForRebuild(int index, EntityComponent entity, NativeAdmissionHistory history)
        {
            _alignment ??= new(_previous.ReadOrder);
            int slot = _alignment.Find(index, _bodies, entity, static body => body.Entity);
            if (slot < 0) return null;
            var prior = _bodies[slot];
            // A checked prefix alone cannot admit a remnant. A missing
            // binding or changed ownership goes through full admission.
            if (!prior.Identity.Ordinary && _rebuildBindings?.CanReadmitStump(slot, prior.Identity.Id, history) != true)
                return null;
            bool retained = _previous.Order.NativePositions[slot] < _checkedCount;
            // Outside the prefix already read in this dispatch, position
            // is only a hint. Even a watched plant must still match.
            bool matched = retained ? StillBound(prior, slot, entity) : Recheck(prior, slot);
            if (!matched) return null;
            _alignment.Confirm(index, slot);
            CountAlignedBody(retained);
            return prior.MatchedAtCapture ? prior : prior with { MatchedAtCapture = true };
        }

        private bool Recheck(BodyCheck prior, int index)
        {
            var match = _rebuildBindings?.Accepted(index) ?? BindingMatch.None;
            if (MatchesBinding(index, match)) return true;
            return prior.Identity.Matches(_provider._entities, out var specId, this, prior.Facts.Body.SpecId) &&
                _provider.MatchesRetainedBody(prior, index, specId, rechecking: true);
        }

        private bool StillBound(BodyCheck prior, int slot, EntityComponent entity)
        {
            if (_rebuildBindings is null || _rebuildBindings.Accepted(slot) == BindingMatch.None)
                return prior.Identity.StillBound(entity);
            VerifyFallbackOwner(prior, entity);
            return true;
        }

        // The worker projects only immutable facts. Native lookups and plant
        // observations stay on the caller. Both use the new Guid order, even
        // though the evidence for a retained owner still uses its old slot.
        internal NativeProjection ProjectRebuild(CapturedBodies rebuild, TimberbornInitialEnvironmentCapture environment)
        {
            if (!SettledFieldWorker.CanReadEntities(rebuild.Ordered.Length)) return rebuild.Project(environment);
            _provider._environment.RequireSettled(environment.Grid);
            return SettledFieldWorker.ReadAlongside(() => rebuild.Project(environment), () =>
                _rebuiltStates = new(rebuild.Ordered.Length,
                    i => ReadRebuilt(rebuild.Ordered[i], rebuild.Order.NativePositions[i])));
        }

        internal TimberbornOwnedRestoreObservation ObserveRebuild(NativeProjection current)
        {
            if (_rebuiltStates is not null) return _rebuiltStates.Pair(current.World, RequireOrder);

            int next = 0;
            return new(current.World, (body, declarations) =>
            {
                int i = next++;
                RequireOrder(i, body, declarations);
                return ReadRebuilt(current.Bodies[i], current.Order.NativePositions[i]);
            });

            void RequireOrder(int i, TimberbornInitialMaterialBody body, TimberbornBodyInventoryDeclarations declarations)
            {
                var facts = current.Bodies[i].Facts;
                if (!ReferenceEquals(facts.Body, body) || !ReferenceEquals(facts.Declarations, declarations))
                    throw new InvalidOperationException("Rebuilt native body or inventory declarations are out of order.");
            }
        }

        private TimberbornRetainedBodyObservation ReadRebuilt(BodyCheck check, int position)
        {
            var facts = check.Facts;
            var roles = facts.Declarations;
            int? resolved = ResolvedSlot(check, position);
            if (resolved is null && !ReferenceEquals(_provider.RequireRetainedEntity(facts.Body.EntityId), check.Entity))
                throw new InvalidOperationException("Body identity differs from the native registry.");

            if (!check.MatchedAtCapture)
                return _provider.ReadState(check.Entity, facts.Body, roles, check.Reason);

            if (facts.Plant is { } plant)
            {
                if (resolved is not int slot) return plant.ReadState(check, roles, BindingMatch.None);
                var match = _rebuildBindings?.RebuiltLifecycle(slot, roles) ?? BindingMatch.None;
                if (!HasStagedLifecycle(match)) return plant.ReadState(check, roles, match);
                CountRebuildPair(match);
                return Plants.Find(slot, facts.Body)
                    ?? throw new InvalidOperationException("Missing verified plant reading during rebuild.");
            }
            if (facts.Simple is { } simple) return simple.ReadState(check, roles);
            return _provider.ReadState(check.Entity, facts.Body, roles, check.Reason);
        }

        internal bool Resolved(NativeProjection current, int index) =>
            ResolvedSlot(current.Bodies[index], current.Order.NativePositions[index]).HasValue;

        private int? ResolvedSlot(BodyCheck check, int position)
        {
            int slot = _alignment?.ConfirmedSlot(position) ?? -1;
            if (slot < 0) return null;
            var prior = _bodies[slot];
            return ReferenceEquals(prior.Entity, check.Entity) && ReferenceEquals(prior.Facts, check.Facts)
                ? slot : null;
        }
    }
}
