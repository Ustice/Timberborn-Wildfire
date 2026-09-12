using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    /// <summary>Admit settled native membership for saving without advancing or replacing GPU material.</summary>
    internal TimberbornWildfirePersistenceSnapshot CaptureCurrentNativeWorld(TimberbornAshFieldSnapshot ash,
        TimberbornBeaverFieldBehaviorSnapshot beavers,
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> captureDuringScope)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        RequireUsable();
        if (DesiredWorldCapability != TimberbornDesiredWorldCapability.CompleteStaged)
            throw new NotSupportedException("Native-world capture requires complete desired-world evidence.");
        _operationActive = true;
        try
        {
            return _guard.CaptureAtRest(() =>
            {
                var prepared = PrepareNativeLifecycle(captureDuringScope);
                var snapshot = CaptureDuringScope(ash, beavers, prepared.Registry, prepared.Damage, prepared.Consumer);
                // Validate the complete saved authority before publishing new membership. The
                // GPU retains old active/archive cells; the next step replans their handoff.
                Registry = prepared.Registry; Damage = prepared.Damage; Consumer = prepared.Consumer;
                return snapshot;
            });
        }
        finally { _operationActive = false; }
    }
}
