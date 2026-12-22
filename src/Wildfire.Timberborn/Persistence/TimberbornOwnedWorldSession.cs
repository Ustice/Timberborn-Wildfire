using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Persistence;

/// <summary>Unpublished complete owned session. The caller publishes this bundle once after native loading settles.</summary>
public sealed partial class TimberbornOwnedWorldSession<TSimulator> : IDisposable, ITimberbornBurnDamageTargetStateProvider
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    private readonly INativeResourceMutationGuard _guard;
    private readonly TimberbornOwnedNativeEffects _effects;
    private bool _disposed;
    private bool _operationActive;
    public TimberbornDesiredWorldCapability DesiredWorldCapability { get; }
    public TSimulator Simulator { get; }
    public TimberbornNativeMaterialRegistry Registry { get; private set; }
    public TimberbornBurnDamageService Damage { get; private set; }
    public TimberbornOwnedDeltaConsumer Consumer { get; private set; }
    private TimberbornOwnedWorldSession(TSimulator simulator, TimberbornNativeMaterialRegistry registry,
        TimberbornBurnDamageService damage, TimberbornOwnedDeltaConsumer consumer, INativeResourceMutationGuard guard,
        TimberbornOwnedNativeEffects effects, TimberbornDesiredWorldCapability desiredWorldCapability)
    {
        Simulator = simulator;
        Registry = registry;
        Damage = damage;
        Consumer = consumer;
        _guard = guard;
        _effects = effects;
        DesiredWorldCapability = desiredWorldCapability;
    }

    // Publishing a replacement can change Damage on either a step or a save.
    // Long-lived observers read through the session so they never pin the opening registry.
    bool ITimberbornBurnDamageTargetStateProvider.TryGetStateForCell(int cellIndex, out TimberbornBurnDamageTargetState state)
        => Damage.TryGetStateForCell(cellIndex, out state);

    bool ITimberbornBurnDamageTargetStateProvider.TryGetState(TimberbornBurnDamageTargetKey targetKey, out TimberbornBurnDamageTargetState state)
        => Damage.TryGetState(targetKey, out state);

    bool ITimberbornBurnDamageTargetStateProvider.TryGetAppliedEvent(TimberbornBurnDamageTargetKey targetKey, out TimberbornBurnDamageAppliedEvent appliedEvent)
        => Damage.TryGetAppliedEvent(targetKey, out appliedEvent);

    public TimberbornWildfirePersistenceSnapshot Capture(TimberbornAshFieldSnapshot ash, TimberbornBeaverFieldBehaviorSnapshot beavers)
    {
        RequireUsable();
        return _guard.CaptureAtRest(() => CaptureDuringScope(ash, beavers));
    }

    /// <summary>Accept a snapshot only after exact current native facts pass complete restore staging.</summary>
    internal TimberbornWildfirePersistenceSnapshot CaptureCurrentWorld(TimberbornAshFieldSnapshot ash,
        TimberbornBeaverFieldBehaviorSnapshot beavers,
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedRestoreObservation> captureDuringScope)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        RequireUsable();
        if (DesiredWorldCapability != TimberbornDesiredWorldCapability.CompleteStaged)
            throw new NotSupportedException("Current-world capture requires complete desired-world evidence.");
        _operationActive = true;
        try
        {
            return _guard.CaptureAtRest(() =>
            {
                // Validate staged definitions and exact rereads without publishing, uploading or
                // ticking. Native lifecycle changes must be admitted by advancement first.
                PrepareRetainedWorld(captureDuringScope);
                return CaptureDuringScope(ash, beavers);
            });
        }
        finally { _operationActive = false; }
    }

    private TimberbornWildfirePersistenceSnapshot CaptureDuringScope(TimberbornAshFieldSnapshot ash,
        TimberbornBeaverFieldBehaviorSnapshot beavers)
        => CaptureDuringScope(ash, beavers, Registry, Damage, Consumer);

    private TimberbornWildfirePersistenceSnapshot CaptureDuringScope(TimberbornAshFieldSnapshot ash,
        TimberbornBeaverFieldBehaviorSnapshot beavers, TimberbornNativeMaterialRegistry registry,
        TimberbornBurnDamageService damage, TimberbornOwnedDeltaConsumer consumer)
    {
        var simulation = Simulator.CaptureSnapshot();
        var history = consumer.CopyHistoryDuringCapture();
        var result = new TimberbornWildfirePersistenceSnapshot(2, null, ash, beavers,
            TimberbornWildfirePersistenceCodec.CaptureConsequences(damage), new(simulation, registry.CaptureBindings(), history));
        history.ValidateAssociation(simulation, result.OwnedMaterial!.Bindings, result.Consequences);
        return result;
    }

    /// <summary>Restores saved authority for diagnosis only; desired projections/environment are unavailable.</summary>
    public static TimberbornOwnedWorldSession<TSimulator> PrepareDiagnosticRestore(TimberbornWildfirePersistenceSnapshot snapshot,
        IEnumerable<int> solidTerrain, Func<FireSimSnapshot, TSimulator> createSimulator,
        Func<FireGrid, IReadOnlyList<Guid>, IReadOnlyList<TimberbornInitialMaterialBody>> captureRetainedBodies,
        TimberbornOwnedNativeEffects effects, INativeResourceMutationGuard guard, TimberbornResourceFuelCatalog? catalog = null)
    {
        return guard.CaptureAtRest(() => PrepareRestoreDuringCapture(snapshot, solidTerrain, createSimulator, captureRetainedBodies, effects, guard, catalog));
    }

    private static TimberbornOwnedWorldSession<TSimulator> PrepareRestoreDuringCapture(TimberbornWildfirePersistenceSnapshot snapshot,
        IEnumerable<int> solidTerrain, Func<FireSimSnapshot, TSimulator> createSimulator,
        Func<FireGrid, IReadOnlyList<Guid>, IReadOnlyList<TimberbornInitialMaterialBody>> captureRetainedBodies,
        TimberbornOwnedNativeEffects effects, INativeResourceMutationGuard guard, TimberbornResourceFuelCatalog? catalog)
    {
        var material = RequireSavedRestoreAuthority(snapshot);
        var history = material.History!;
        var simulation = material.CaptureSimulation();
        var registry = new TimberbornNativeMaterialRegistry(simulation.Grid, solidTerrain);
        registry.RestoreBindings(material.Bindings);
        // Native provider captures exact required Guids under this same scope; initial eligibility is irrelevant.
        var ids = history.Owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody).Select(owner => owner.EntityId).ToArray();
        var facts = (captureRetainedBodies(simulation.Grid, Array.AsReadOnly(ids)) ??
            throw new InvalidOperationException("No retained native body facts returned.")).ToArray();
        var damage = TimberbornBurnDamageService.CreateFromSavedOwnedDefinitions(simulation.Grid, history, snapshot.Consequences, facts);
        TSimulator? simulator = null;
        try
        {
            simulator = CreateExactRestoredSimulator(simulation, createSimulator);
            var consumer = TimberbornOwnedDeltaConsumer.CreateFromHistory(registry, damage, effects, guard, history, catalog);
            if (ids.Any(id => effects.Bodies.ObservePresence(id) != TimberbornOwnedBodyPresence.Live))
                throw new ArgumentException("A required native owner disappeared during restore staging.");
            // Backend construction and native observers may invoke callbacks. Presence alone cannot
            // certify that the definitions, placement and quantities used for staging are still current.
            var finalFacts = (captureRetainedBodies(simulation.Grid, Array.AsReadOnly(ids)) ??
                throw new InvalidOperationException("No final retained native body facts returned.")).ToArray();
            if (facts.Length != finalFacts.Length || !facts.OrderBy(body => body.EntityId)
                    .Zip(finalFacts.OrderBy(body => body.EntityId), (before, after) => before.SameReadings(after)).All(same => same))
                throw new ArgumentException("Native body facts changed during restore staging.");
            FireSimSnapshotInspection.RequireUnchanged(simulation,
                FireSimSnapshotValidation.ValidateAndClone(simulator.CaptureSnapshot()));
            return new(simulator, registry, damage, consumer, guard, effects, TimberbornDesiredWorldCapability.DiagnosticOnly);
        }
        catch
        {
            simulator?.Dispose();
            throw;
        }
    }
    private void RequireUsable()
    {
        RequireAvailable();
        _guard.ThrowIfSaveUnsafe();
    }

    private void RequireAvailable()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(TimberbornOwnedWorldSession<TSimulator>));
        if (_operationActive) throw new InvalidOperationException("Owned world operations cannot reenter or be captured before completion.");
    }
    public void Dispose()
    {
        if (_disposed)
            return;
        if (_operationActive) throw new InvalidOperationException("Cannot dispose an owned world during an active operation.");
        _disposed = true;
        Simulator.Dispose();
    }
}

/// <summary>Desired native definition availability, never permission to bypass material reconciliation before Tick.</summary>
public enum TimberbornDesiredWorldCapability { DiagnosticOnly, CompleteStaged }
