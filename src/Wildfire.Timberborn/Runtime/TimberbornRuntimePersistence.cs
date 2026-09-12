namespace Wildfire.Timberborn.Runtime;

/// <summary>
/// Retains the exact saved payload until a ready runtime can replace it. A world
/// that cannot initialize must not turn its saved Wildfire state into empty state.
/// </summary>
public sealed class TimberbornRuntimePersistence
{
    private string? _savedEncoding;
    private bool _requiresOwnedCapture;

    public TimberbornWildfirePersistenceSnapshot? LoadedSnapshot { get; private set; }
    public Exception? LoadFailure { get; private set; }
    public bool HasNoSavedState => _savedEncoding is null && LoadFailure is null;

    public void Load(Func<string?> readSavedEncoding)
    {
        Reset();
        try
        {
            _savedEncoding = readSavedEncoding();
            LoadedSnapshot = _savedEncoding is null ? null : TimberbornWildfirePersistenceCodec.Decode(_savedEncoding);
            _requiresOwnedCapture = LoadedSnapshot?.OwnedMaterial is not null;
            if (LoadedSnapshot?.OwnedMaterial is { } owned && owned.History?.NativeDefinitions?.HasInventoryDeclarations != true)
                throw new NotSupportedException("Owned runtime restore requires complete OWNED4 native definition and inventory evidence; the original payload is preserved.");
        }
        catch (Exception exception)
        {
            LoadFailure = exception;
        }
    }

    public string? EncodeForSave(
        TimberbornRuntimeInitializationState state,
        Func<TimberbornWildfirePersistenceSnapshot> captureReadyState)
    {
        if (LoadFailure is not null && _savedEncoding is null)
        {
            throw new InvalidOperationException(
                "Cannot save Wildfire state because the original saved payload could not be read.", LoadFailure);
        }

        if (state != TimberbornRuntimeInitializationState.Ready || LoadFailure is not null)
        {
            return _savedEncoding;
        }

        // Capture/encoding must both succeed before the original is replaced.
        var snapshot = captureReadyState();
        if (_requiresOwnedCapture && snapshot.OwnedMaterial is null)
            throw new InvalidOperationException("A complete owned save cannot be replaced by legacy or empty runtime state.");
        string encoded = TimberbornWildfirePersistenceCodec.Encode(snapshot);
        _savedEncoding = encoded;
        _requiresOwnedCapture = snapshot.OwnedMaterial is not null;
        return encoded;
    }

    public void ReleaseRestoredSnapshot() => LoadedSnapshot = null;

    public void Reset()
    {
        _savedEncoding = null;
        _requiresOwnedCapture = false;
        LoadedSnapshot = null;
        LoadFailure = null;
    }
}
