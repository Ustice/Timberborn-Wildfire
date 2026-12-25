using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.Persistence;
using Timberborn.SingletonSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Beavers;

// One position survey feeds both neighborhood smoke and direct flame contact.
// Their saved state has different lifetimes during world preparation.
public sealed class ResidentExposure : ILoadableSingleton, IUnloadableSingleton
{
    private readonly BeaverFlameInjuries _flameContacts;
    private readonly List<Guid> _touching = new();
    private readonly EventBus _events;
    private readonly ILoc _loc;
    private readonly ITimberbornFireLogSink _log;
    private readonly TimberbornBeaverFieldExposureTelemetry _telemetry;
    private readonly TimberbornEntityRegistryBeaverWorkerSpeedAdapter _reactions;
    private readonly TimberbornBeaverFieldBehaviorDispatcher _behavior;

    public ResidentExposure(EntityRegistry registry, ITimberbornBeaverPositionProvider positions,
        ITimberbornGpuVisualFieldSurface surface, ILoc loc, ITimberbornFireLogSink log, EventBus events)
    {
        _events = events;
        _flameContacts = new(registry, log);
        _loc = loc;
        _log = log;
        _telemetry = new(positions, surface, log);
        _reactions = new(registry, loc, log);
        _behavior = new(new TimberbornWorkerSpeedBeaverFieldBehaviorActuator(_reactions), log);
    }

    public void Load() => _events.Register(this);
    public void Unload() => _events.Unregister(this);

    [OnEvent]
    public void OnDeleted(EntityDeletedEvent deleted) => _reactions.ForgetDeleted(deleted.Entity);

    internal event Action<Vector3>? Cough;
    internal TimberbornBeaverFieldExposureSnapshot LastExposure => _telemetry.LastSnapshot;
    internal TimberbornBeaverFieldBehaviorCounters Counters => _behavior.Counters;

    // World preparation can clear the live reactions more than once. Keep
    // the original field until a ready save can replace it alongside the dose.
    private string? _savedBaselines;

    internal void ResetEffects()
    {
        _savedBaselines = null;
        _flameContacts.Clear();
    }

    internal void LoadEffects(IObjectLoader loader)
    {
        if (loader.Has(TimberbornWildfirePersistenceKeys.FlameContacts))
            _flameContacts.Restore(loader.Get(TimberbornWildfirePersistenceKeys.FlameContacts));
        _savedBaselines = loader.Has(TimberbornWildfirePersistenceKeys.SmokeBaselines)
            ? loader.Get(TimberbornWildfirePersistenceKeys.SmokeBaselines) : null;
    }

    internal void SaveEffects(IObjectSaver state, bool ready)
    {
        if (_flameContacts.Encode() is { } contacts)
            state.Set(TimberbornWildfirePersistenceKeys.FlameContacts, contacts);
        if (ready) _savedBaselines = _reactions.EncodeBaselines();
        if (_savedBaselines is not null)
            state.Set(TimberbornWildfirePersistenceKeys.SmokeBaselines, _savedBaselines);
    }

    internal void ClearSmoke() => _behavior.Clear();
    internal TimberbornBeaverFieldBehaviorSnapshot CaptureSmoke() => _behavior.CaptureState();

    internal void RestoreSmoke(TimberbornBeaverFieldBehaviorSnapshot state)
    {
        _behavior.RestoreState(state);
        _reactions.RestoreActive(_behavior.ActiveSmokeReactions, _savedBaselines);
    }

    internal void Observe(TimberbornFireSystem fire, uint tick, TimberbornPlayerFireAlertSink alerts)
    {
        try
        {
            var grid = fire.RequireInitializedGrid();
            var exposure = _telemetry.Sample(grid, tick, fire.Simulator as TimberbornComputeFireSimulator, out var residents);
            _behavior.Dispatch(exposure, tick);
            if (fire.Simulator is TimberbornComputeFireSimulator simulator)
            {
                _touching.Clear();
                if (residents.IsAvailable) simulator.FindFlameContacts(tick, residents.Beavers, _touching);
                // An empty observation also advances the clock and breaks consecutive contact.
                _flameContacts.Advance(tick, _touching);
            }

            if (_behavior.NewSmokeReactions is { Count: > 0 } warning)
                alerts.PublishSmokeWarning(tick, grid, warning, _loc.T(warning.MessageKey));
            EmitCoughs(exposure, tick);
        }
        catch (TimberbornBeaverFieldDeliveryException)
        {
            // The outer dispatch guard blocks saves after incomplete native delivery.
            throw;
        }
        catch (Exception exception)
        {
            try
            {
                _log.Warning(
                    $"wildfire_timberborn_beaver_field_behavior_dispatch_failed tick={tick} message={TimberbornLog.FormatToken(exception.Message)}");
            }
            catch { /* Reporting an observation failure cannot invalidate completed actor state. */ }
        }
    }

    private void EmitCoughs(TimberbornBeaverFieldExposureSnapshot exposure, uint tick)
    {
        if (Cough is not { } cough || exposure.ExposedBeavers == 0) return;
        foreach (var resident in exposure.Classifications)
            if (_behavior.AppliedSlowdown(resident.BeaverId, tick))
                cough(new(resident.X + .5f, resident.Z + .45f, resident.Y + .5f));
    }
}
