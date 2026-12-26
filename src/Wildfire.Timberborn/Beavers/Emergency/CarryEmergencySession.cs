using Timberborn.SingletonSystem;
using Timberborn.WorldPersistence;

namespace Wildfire.Timberborn.Beavers.Emergency;

/// <summary>Game-context lifetime; guards saving even if the affected entity has been removed.</summary>
public sealed class CarryEmergencySession : ISaveableSingleton, IUpdatableSingleton
{
    public const string OptInSwitch = "--wildfire-enable-carry-emergency";
    public bool AdmissionsEnabled { get; } = Environment.GetCommandLineArgs().Contains(OptInSwitch, StringComparer.Ordinal);
    public CarryEmergencySafety Safety { get; } = new();
    private readonly Queue<CarryEmergencyWalk> _loading = new();
    private CarryEmergencyBehaviorAccess? _access;
    public CarryEmergencyBehaviorAccess Access => _access ??= CarryEmergencyBehaviorAccess.CreateVerified();

    // Native post-load can run after the singleton load hook. Finish even on
    // a paused map, without scanning the population or touching ordinary jobs.
    internal void ObserveLoad(CarryEmergencyWalk walk) => _loading.Enqueue(walk);
    public void UpdateSingleton()
    {
        while (_loading.TryDequeue(out var walk)) walk.CompleteLoad();
    }

    public void Save(ISingletonSaver saver) => Safety.ThrowIfSaveUnsafe();
}
