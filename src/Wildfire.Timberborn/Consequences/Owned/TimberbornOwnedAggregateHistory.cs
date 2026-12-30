using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Consequences;

public sealed partial class TimberbornOwnedDeltaConsumer
{
    private OwnedNativeDefinitionSet? _nativeDefinitions;
    private TimberbornOwnedConsequenceSnapshot? _planningHistory;

    public TimberbornOwnedConsequenceSnapshot CaptureHistory() => _guard.CaptureAtRest(CopyHistoryDuringCapture);

    // Called only under this consumer's same runtime guard, including complete world capture.
    internal TimberbornOwnedConsequenceSnapshot CopyHistoryDuringCapture() => CopyHistory(HistoryRead.Save);

    // Candidate input for explicit lifecycle planning only. It cannot be published or saved until
    // settled native membership is revalidated and every absent retained owner is retired.
    internal TimberbornOwnedConsequenceSnapshot CopyHistoryForLifecycleDuringCapture() => CopyHistory(HistoryRead.Planning);

    // A freshly staged consumer still needs live evidence for every owner,
    // but can check the history it just restored instead of serializing it.
    internal TimberbornOwnedConsequenceSnapshot CopyStagedHistoryDuringCapture() => CopyHistory(HistoryRead.Staged);

    private enum HistoryRead { Planning, Staged, Save }

    private TimberbornOwnedConsequenceSnapshot CopyHistory(HistoryRead mode)
    {
        if (_consuming) throw new InvalidOperationException("Cannot capture consequence history during delivery.");
        _consuming = true;
        try
        {
            // Only planning may borrow immutable history. Saves always recheck native
            // presence. Natural deliveries and presentation replays invalidate progress.
            if (mode != HistoryRead.Save && _planningHistory is { } previous &&
                _storage.MatchesCredit(previous) && _origins.MatchesAccounting(previous.Owners, _damage))
            {
#if WILDFIRE_VERIFY_PROJECTION
                // Accounting was just checked against live registrations. Also compare
                // every private sink value independently of delivery invalidation.
                var credits = _storage.CaptureCredit(previous.Owners)
                    .OrderBy(c => c.EntityId).ThenBy(c => c.ResourceId, StringComparer.Ordinal);
                static (Guid, string, int, byte) Credit(OwnedStorageCredit c) =>
                    (c.EntityId, c.ResourceId, c.FractionalBudget, c.FuelValue);
                if (!previous.StorageCredits.Select(Credit).SequenceEqual(credits.Select(Credit)) ||
                    !previous.Natural.Select(Progress).SequenceEqual(previous.Owners
                        .Where(owner => owner.Family is NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop)
                        .Select(owner => Progress(owner.Family == NativeBurnTargetFamily.Tree
                            ? _trees.CaptureProgress(owner) : _crops.CaptureProgress(owner)))))
                    throw new InvalidOperationException("Cached history differs from live consequence progress.");
                static (Guid, int, bool, bool, bool, OwnedCharredPresentation) Progress(OwnedNaturalProgress item) =>
                    (item.EntityId, item.AppliedYieldLoss, item.DryRequestSatisfied, item.DeathRequestSatisfied,
                        item.LeftoverRequestSatisfied, item.DesiredPresentation);
#endif
                if (mode == HistoryRead.Staged) RequireStagedPresence(previous.Owners);
                return previous;
            }
            var owners = _origins.Capture(_damage);
            if (mode != HistoryRead.Planning) RequirePresence(owners);
            var natural = owners.Where(owner => owner.Family is NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop)
                .Select(owner => owner.Family == NativeBurnTargetFamily.Tree ? _trees.CaptureProgress(owner) : _crops.CaptureProgress(owner));
            var history = new TimberbornOwnedConsequenceSnapshot(owners, natural,
                _storage.CaptureCredit(owners), _nativeDefinitions?.ForSnapshot(owners));
            if (mode != HistoryRead.Save) _planningHistory = history;
            return history;
        }
        finally { _consuming = false; }
    }

    private void RequireStagedPresence(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        // Only a witnessed native dispatch permits a simultaneous registry
        // read. Saving, older snapshots and other adapters stay serial.
        if (_nativeDefinitions is not null && _guard is NativeResourceCoordinator { DispatchCapture: not null } &&
            _bodies is TimberbornOwnedBodyLiveness native && native.TryCheckRegistered(owners)) return;
        RequirePresence(owners);
    }

    private void RequirePresence(IReadOnlyList<OwnedConsequenceOwner> owners)
    {
        if (owners.Any(owner => owner.Retention == OwnedBodyRetention.RetiredNativeOwner &&
            _bodies.ObservePresence(owner.EntityId) != TimberbornOwnedBodyPresence.Absent))
            throw new InvalidOperationException("A native registry entry remains for a retired owner; it cannot be saved as a tombstone.");
        if (_nativeDefinitions is not null && owners.Any(owner => owner.Retention == OwnedBodyRetention.RetainedBody &&
            _bodies.ObservePresence(owner.EntityId) != TimberbornOwnedBodyPresence.Live))
            throw new InvalidOperationException("Cannot capture a witnessed retained body whose native entity is missing; removal must settle first.");
    }

    internal static TimberbornOwnedDeltaConsumer CreateFromHistory(TimberbornNativeMaterialRegistry registry,
        TimberbornBurnDamageService damage, TimberbornOwnedNativeEffects effects, INativeResourceMutationGuard guard,
        TimberbornOwnedConsequenceSnapshot history, TimberbornResourceFuelCatalog? catalog = null)
    {
        // Caller owns the same guard read scope throughout restore construction.
        var consumer = new TimberbornOwnedDeltaConsumer(registry, damage, effects, guard, Array.Empty<TimberbornOwnedBodyRegistration>(), catalog);
        consumer._origins.Restore(history, effects.Bodies);
        // The snapshot sorts both sets by Guid and requires one progress row
        // for every natural owner, including retired ones.
        bool needsNormalization = false;
        var rows = history.NaturalRows;
        int natural = 0;
        foreach (var owner in history.OwnerRows)
        {
            if (owner.Family is not (NativeBurnTargetFamily.Tree or NativeBurnTargetFamily.Crop)) continue;
            var progress = rows[natural++];
            if (progress.EntityId != owner.EntityId)
                throw new InvalidOperationException("Natural history is out of owner order.");
            if (progress.LeftoverRequestSatisfied && progress.DesiredPresentation != OwnedCharredPresentation.BurnedLeftover)
                needsNormalization = true;
            if (owner.Family == NativeBurnTargetFamily.Tree) consumer._trees.RestoreProgress(owner, progress);
            else consumer._crops.RestoreProgress(owner, progress);
        }
        consumer._storage.RestoreCredit(history);
        consumer._nativeDefinitions = history.NativeDefinitions;
        // Older presentations can normalize to BurnedLeftover during restore.
        // In that case obtain the normalized progress from the sinks first.
        if (!needsNormalization)
            consumer._planningHistory = history;
        return consumer;
    }
}
