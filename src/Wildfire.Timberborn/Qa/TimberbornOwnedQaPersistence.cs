#if WILDFIRE_DEVELOPMENT_QA
using Timberborn.Persistence;
using Timberborn.WorldPersistence;

namespace Wildfire.Timberborn.Qa;

public sealed partial class TimberbornOwnedImportDiagnostics
{
    private static readonly SingletonKey CheckpointKey = new("WildfireOwnedDevelopmentSession");
    private static readonly PropertyKey<string> CheckpointSnapshot = new("Snapshot");
    private readonly ISingletonLoader _singletonLoader;
    private readonly Func<TimberbornWildfirePersistenceSnapshot, TimberbornOwnedQaSession> _restoreSession;
    private string? _pendingCheckpoint;
    private bool _persistSession;

    public void Load()
    {
        if (_singletonLoader.TryGetSingleton(CheckpointKey, out var loader) && loader.Has(CheckpointSnapshot))
            _pendingCheckpoint = loader.Get(CheckpointSnapshot);
    }

    public void Save(ISingletonSaver saver)
    {
        if (_pendingCheckpoint is not null)
            throw new InvalidOperationException("Resume or explicitly stop the saved development owned session before saving this QA world.");
        if (!_persistSession) return;
        var session = _qaSession ?? throw new InvalidOperationException("The checkpointed owned session is unavailable.");
        // Capture performs full native preflight and final reread. Never retain an old payload
        // across native edits or rebuild it from current stock when capture is unavailable.
        var encoded = session.EncodeCurrentSnapshot();
        saver.GetSingleton(CheckpointKey).Set(CheckpointSnapshot, encoded);
        _log.Info("wildfire_owned_qa checkpoint_saved=true gameplay_published=false");
    }

    private string EnableCheckpoint()
    {
        var session = _qaSession ?? throw new InvalidOperationException("Start an owned QA session first.");
        var detail = session.Describe("checkpoint_enabled");
        _persistSession = true;
        return detail;
    }

    private string ResumeCheckpoint()
    {
        if (_qaSession is not null) throw new InvalidOperationException("An owned QA session is already active.");
        var encoded = _pendingCheckpoint ?? throw new InvalidOperationException("This native save has no development owned checkpoint.");
        var restored = _restoreSession(TimberbornWildfirePersistenceCodec.Decode(encoded));
        try
        {
            if (!string.Equals(encoded, restored.EncodeCurrentSnapshot(), StringComparison.Ordinal))
                throw new InvalidOperationException("Native checkpoint restore changed complete owned authority.");
            var presentation = restored.RestorePresentation();
            if (!string.Equals(encoded, restored.EncodeCurrentSnapshot(), StringComparison.Ordinal))
                throw new InvalidOperationException("Presentation restoration changed complete owned authority.");
            var detail = restored.Describe("restored_from_native_save");
            _qaSession = restored;
            _pendingCheckpoint = null;
            _persistSession = true;
            return $"{detail} {presentation}";
        }
        catch { restored.Dispose(); throw; }
    }
}
#endif
