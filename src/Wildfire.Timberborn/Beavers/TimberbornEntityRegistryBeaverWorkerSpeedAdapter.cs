using Timberborn.BonusSystem;
using Timberborn.Localization;
using Timberborn.Beavers;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.StatusSystem;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.Beavers;

public sealed class TimberbornEntityRegistryBeaverWorkerSpeedAdapter : ITimberbornBeaverWorkerSpeedAdapter
{
    // Another resident's callback can remove this actor after sampling.
    // Only a lookup before the first write can safely skip the reaction.
    private static readonly TimberbornBeaverWorkerSpeedResult MissingResident =
        new(TimberbornBeaverFieldBehaviorActuatorStatus.Unsupported, "no_living_beaver");

    private const string WorkingSpeed = "WorkingSpeed";
    private readonly EntityRegistry _entityRegistry;
    private readonly ILoc _loc;
#if WILDFIRE_STAGE_TRACE
    private readonly ITimberbornFireLogSink _log;
#endif
    private readonly Dictionary<string, SmokePenalty> _penalties = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TimberbornBeaverSmokeStatusToggles> _statusTogglesByBeaverId =
        new(StringComparer.Ordinal);

    public TimberbornEntityRegistryBeaverWorkerSpeedAdapter(EntityRegistry entityRegistry, ILoc loc)
        : this(entityRegistry, loc, NullTimberbornFireLogSink.Instance) { }

    public TimberbornEntityRegistryBeaverWorkerSpeedAdapter(EntityRegistry entityRegistry, ILoc loc, ITimberbornFireLogSink log)
    {
#if WILDFIRE_STAGE_TRACE
        _log = log ?? throw new ArgumentNullException(nameof(log));
#endif
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
        _loc = loc ?? throw new ArgumentNullException(nameof(loc));
    }

    internal string? EncodeBaselines() => _penalties.Count == 0 ? null :
        SmokeBaselines.Encode(_penalties.Select(p => (p.Key, p.Value.Baseline)));

    // Bonuses and status toggles belong to this native session. Recreate
    // only active effects without advancing exposure, cooldown or alerts.
    internal void RestoreActive(IEnumerable<TimberbornBeaverFieldBehaviorStateEntry> reactions, string? saved)
    {
        // Validate every association before the first native write. Old saves
        // and residents without a Worker have no recorded contribution.
        var baselines = saved is null ? null : SmokeBaselines.Decode(saved, reactions);
        foreach (var entry in reactions)
        {
            float multiplier = TimberbornWorkerSpeedBeaverFieldBehaviorActuator
                .SmokeReactionWorkingSpeedMultiplier(entry.LastAction);
            ApplyReaction(entry.BeaverId, entry.LastAction, multiplier, baselines?[entry.BeaverId]);
        }
    }

    public TimberbornBeaverWorkerSpeedResult ApplySmokeReaction(
        string beaverId, TimberbornBeaverFieldBehaviorAction action, float multiplier) =>
        ApplyReaction(beaverId, action, multiplier, null);

    private TimberbornBeaverWorkerSpeedResult ApplyReaction(string beaverId,
        TimberbornBeaverFieldBehaviorAction action, float multiplier, float? restoredBaseline)
    {
        if (LivingBeaver(beaverId) is not { } entity) return MissingResident;
        var speed = ReadSpeed(entity, beaverId);
        entity.TryGetComponent(out StatusSubject status);
        bool register = !_statusTogglesByBeaverId.TryGetValue(beaverId, out var toggles);
        if (status is not null && register) toggles = TimberbornBeaverSmokeStatusToggles.Create(_loc);
        try
        {
            if (status is not null)
            {
                if (register)
                {
                    _statusTogglesByBeaverId.Add(beaverId, toggles!);
                    toggles!.Register(status);
                }
                toggles!.Apply(entity, action);
                speed = AfterStatus(entity, beaverId);
            }
            if (speed is { } worker)
                ApplyPenalty(beaverId, worker, multiplier, action, restoredBaseline);
            return TimberbornBeaverWorkerSpeedResult.Applied;
        }
        catch (Exception exception)
        {
            throw new TimberbornBeaverFieldDeliveryException(beaverId, exception);
        }
    }

    public TimberbornBeaverWorkerSpeedResult RecoverSmokeReaction(string beaverId)
    {
        if (LivingBeaver(beaverId) is not { } entity) return MissingResident;
        var speed = ReadSpeed(entity, beaverId);
        try
        {
            if (_statusTogglesByBeaverId.TryGetValue(beaverId, out var toggles))
            {
                toggles.DeactivateAll();
                speed = AfterStatus(entity, beaverId);
            }
            if (_penalties.Remove(beaverId, out var penalty))
            {
                penalty.Release();
#if WILDFIRE_STAGE_TRACE
                TraceSpeed(beaverId, "Recovered", speed!.Value, penalty.Baseline);
#endif
            }
            return TimberbornBeaverWorkerSpeedResult.Applied;
        }
        catch (Exception exception)
        {
            throw new TimberbornBeaverFieldDeliveryException(beaverId, exception);
        }
    }

    // Worker.Tick replaces the worker field from BonusManager every native tick.
    // Keep one additive contribution. Only escalation changes its size. Removing
    // exactly that contribution preserves independent changes during exposure.
    private sealed record SmokePenalty(BonusManager Manager, float Baseline, float Delta)
    {
        internal void Release() => Manager.RemoveBonus(WorkingSpeed, Delta);
    }

    private void ApplyPenalty(string id, WorkerSpeed speed, float multiplier,
        TimberbornBeaverFieldBehaviorAction action, float? restoredBaseline)
    {
        _penalties.TryGetValue(id, out var prior);
        float baseline = prior?.Baseline ?? restoredBaseline ?? speed.Multiplier;
        float delta = baseline * (multiplier - 1f);
        float difference = delta - (prior?.Delta ?? 0f);
        if (difference < 0)
        {
            // AddBonus writes before notifying listeners. If one throws, the
            // runtime blocks saving and teardown still knows what to remove.
            _penalties[id] = new(speed.Manager, baseline, delta);
            speed.Manager.AddBonus(WorkingSpeed, difference);
        }
#if WILDFIRE_STAGE_TRACE
        TraceSpeed(id, action.ToString(), speed, baseline);
#endif
    }

    private readonly record struct WorkerSpeed(BonusManager Manager, float Multiplier, float PreviousTick);

    private WorkerSpeed? ReadSpeed(EntityComponent entity, string id)
    {
        entity.TryGetComponent(out Worker worker);
        entity.TryGetComponent(out BonusManager manager);
        if (_penalties.TryGetValue(id, out var penalty) &&
            (worker is null || !ReferenceEquals(penalty.Manager, manager)))
            throw new InvalidOperationException("Smoke worker lost the original bonus manager.");
        if (worker is null) return null;
        if (manager is null) throw new InvalidOperationException("Worker has no bonus manager.");
        return new(manager, manager.Multiplier(WorkingSpeed), worker.WorkingSpeedMultiplier);
    }

    private WorkerSpeed? AfterStatus(EntityComponent expected, string id)
    {
        if (!ReferenceEquals(LivingBeaver(id), expected))
            throw new InvalidOperationException("Smoke actor changed during native status callbacks.");
        return ReadSpeed(expected, id);
    }

#if WILDFIRE_STAGE_TRACE
    private void TraceSpeed(string id, string action, WorkerSpeed speed, float baseline) =>
        _log.Info(FormattableString.Invariant(
            $"wildfire_smoke_speed action={action} baseline={baseline:R} actual={speed.Manager.Multiplier(WorkingSpeed):R} worker={speed.PreviousTick:R} id={id}"));
#endif

    // EntityDeletedEvent follows native component teardown. Drop references
    // without calling the retired bonus manager or its status subscribers.
    // A missed sample or a dead character awaiting deletion is insufficient.
    internal void ForgetDeleted(EntityComponent entity)
    {
        if (_penalties.Count == 0 && _statusTogglesByBeaverId.Count == 0) return;
        if (!entity.Deleted || !entity.TryGetComponent(out Beaver _)) return;
        string id = entity.EntityId.ToString();
        _penalties.Remove(id);
        _statusTogglesByBeaverId.Remove(id);
    }

    public void Clear()
    {
        // A callback can delete another worker while we are clearing this one.
        // Snapshot the keys and claim each effect only when its turn comes.
        foreach (var id in _penalties.Keys.ToArray())
        {
            if (!_penalties.Remove(id, out var penalty)) continue;
            try { penalty.Release(); }
            catch (Exception) { /* Native objects may already be gone during world teardown. */ }
        }
        foreach (var id in _statusTogglesByBeaverId.Keys.ToArray())
            if (_statusTogglesByBeaverId.Remove(id, out var toggles)) toggles.DeactivateForTeardown();
    }

    private EntityComponent? LivingBeaver(string beaverId)
    {
        if (!Guid.TryParse(beaverId, out var id)) return null;
        var entity = _entityRegistry.GetEntity(id);
        return entity is not null && !entity.Deleted && entity.TryGetComponent(out Beaver _) &&
            entity.TryGetComponent(out Character character) && character.Alive ? entity : null;
    }

    private sealed class TimberbornBeaverSmokeStatusToggles
    {
        private const string CoughingStatusIcon = "WildfireCoughingStatus";
        private const string ChokingStatusIcon = "WildfireChokingStatus";

        private readonly StatusToggle _coughingStatus;
        private readonly StatusToggle _chokingStatus;

        private TimberbornBeaverSmokeStatusToggles(StatusToggle coughingStatus, StatusToggle chokingStatus)
        {
            _coughingStatus = coughingStatus;
            _chokingStatus = chokingStatus;
        }

        public static TimberbornBeaverSmokeStatusToggles Create(ILoc loc)
        {
            StatusToggle coughingStatus = StatusToggle.CreateNormalStatusWithFloatingIcon(
                CoughingStatusIcon,
                loc.T("Wildfire.Status.Coughing"),
                delayInHours: 0f);
            StatusToggle chokingStatus = StatusToggle.CreatePriorityStatusWithFloatingIcon(
                ChokingStatusIcon,
                loc.T("Wildfire.Status.Choking"),
                delayInHours: 0f);
            return new TimberbornBeaverSmokeStatusToggles(coughingStatus, chokingStatus);
        }

        public void Register(StatusSubject statusSubject)
        {
            statusSubject.RegisterStatus(_coughingStatus);
            statusSubject.RegisterStatus(_chokingStatus);
        }

        public void Apply(EntityComponent entity, TimberbornBeaverFieldBehaviorAction action)
        {
            var (previous, next) = action == TimberbornBeaverFieldBehaviorAction.ChokingWorkSlowdown
                ? (_coughingStatus, _chokingStatus)
                : (_chokingStatus, _coughingStatus);
            previous.Deactivate();
            // Deactivation can delete the actor. AfterStatus will reject delivery.
            if (!entity.Deleted) next.Activate();
        }

        public void DeactivateAll()
        {
            _coughingStatus.Deactivate();
            _chokingStatus.Deactivate();
        }

        public void DeactivateForTeardown()
        {
            TryDeactivate(_coughingStatus);
            TryDeactivate(_chokingStatus);
        }

        private static void TryDeactivate(StatusToggle statusToggle)
        {
            try
            {
                statusToggle.Deactivate();
            }
            catch (Exception exception) when (exception is NullReferenceException or InvalidOperationException)
            {
                // Timberborn may already be tearing down floating status renderers during exception-save unload.
            }
        }
    }
}
