using Timberborn.BonusSystem;
using Timberborn.Localization;
using Timberborn.Beavers;
using Timberborn.EntitySystem;
using Timberborn.StatusSystem;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.Beavers;

public sealed class TimberbornEntityRegistryBeaverWorkerSpeedAdapter : ITimberbornBeaverWorkerSpeedAdapter
{
    private const string WorkingSpeed = "WorkingSpeed";
    private readonly EntityRegistry _entityRegistry;
    private readonly ILoc _loc;
    private readonly Dictionary<string, SmokePenalty> _penalties = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TimberbornBeaverSmokeStatusToggles> _statusTogglesByBeaverId =
        new(StringComparer.Ordinal);

    public TimberbornEntityRegistryBeaverWorkerSpeedAdapter(EntityRegistry entityRegistry, ILoc loc)
    {
        _entityRegistry = entityRegistry ?? throw new ArgumentNullException(nameof(entityRegistry));
        _loc = loc ?? throw new ArgumentNullException(nameof(loc));
    }

    // Bonuses and status toggles belong to this native session. Recreate
    // only active effects without advancing exposure, cooldown or alerts.
    internal void RestoreActive(IEnumerable<TimberbornBeaverFieldBehaviorStateEntry> reactions)
    {
        foreach (var entry in reactions)
        {
            if (!Guid.TryParse(entry.BeaverId, out var id)) continue;
            var entity = _entityRegistry.GetEntity(id);
            if (entity is null || entity.Deleted || !entity.TryGetComponent(out Beaver _)) continue;
            ApplySmokeReaction(entry.BeaverId, entry.LastAction,
                TimberbornWorkerSpeedBeaverFieldBehaviorActuator.SmokeReactionWorkingSpeedMultiplier(entry.LastAction));
        }
    }

    public TimberbornBeaverWorkerSpeedResult ApplySmokeReaction(
        string beaverId, TimberbornBeaverFieldBehaviorAction action, float multiplier)
    {
        var entity = GetEntityOrThrow(beaverId);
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
                toggles!.Apply(action);
                speed = AfterStatus(entity, beaverId);
            }
            if (speed is { } worker) ApplyPenalty(beaverId, worker, multiplier, action);
            return TimberbornBeaverWorkerSpeedResult.Applied;
        }
        catch (Exception exception)
        {
            throw new TimberbornBeaverFieldDeliveryException(beaverId, exception);
        }
    }

    public TimberbornBeaverWorkerSpeedResult RecoverSmokeReaction(string beaverId)
    {
        var entity = GetEntityOrThrow(beaverId);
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
                TraceSpeed("Recovered", speed!.Value, penalty.Baseline);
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

    private void ApplyPenalty(string id, WorkerSpeed speed, float multiplier, TimberbornBeaverFieldBehaviorAction action)
    {
        _penalties.TryGetValue(id, out var prior);
        float baseline = prior?.Baseline ?? speed.Multiplier;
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
        TraceSpeed(action.ToString(), speed, baseline);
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
        var current = GetEntityOrThrow(id);
        if (!ReferenceEquals(current, expected))
            throw new InvalidOperationException("Smoke actor changed during native status callbacks.");
        return ReadSpeed(current, id);
    }

#if WILDFIRE_STAGE_TRACE
    private static void TraceSpeed(string action, WorkerSpeed speed, float baseline) =>
        UnityEngine.Debug.Log(FormattableString.Invariant(
            $"wildfire_smoke_speed action={action} baseline={baseline:R} actual={speed.Manager.Multiplier(WorkingSpeed):R} worker={speed.PreviousTick:R}"));
#endif

    public void Clear()
    {
        var active = _penalties.Values.ToArray();
        _penalties.Clear();
        foreach (var penalty in active)
        {
            try { penalty.Release(); }
            catch (Exception) { /* Native objects may already be gone during world teardown. */ }
        }
        foreach (var toggles in _statusTogglesByBeaverId.Values.ToArray()) toggles.DeactivateForTeardown();
        _statusTogglesByBeaverId.Clear();
    }

    private EntityComponent GetEntityOrThrow(string beaverId)
    {
        if (!Guid.TryParse(beaverId, out Guid entityId))
        {
            throw new InvalidOperationException($"Invalid beaver id: {beaverId}.");
        }

        EntityComponent entity = _entityRegistry.GetEntity(entityId);
        if (!entity.TryGetComponent(out Beaver _))
        {
            throw new InvalidOperationException($"Entity {beaverId} is not a beaver.");
        }

        return entity;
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

        public void Apply(TimberbornBeaverFieldBehaviorAction action)
        {
            if (action == TimberbornBeaverFieldBehaviorAction.ChokingWorkSlowdown)
            {
                _coughingStatus.Deactivate();
                _chokingStatus.Activate();
                return;
            }

            _chokingStatus.Deactivate();
            _coughingStatus.Activate();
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
