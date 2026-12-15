namespace Wildfire.Core;

/// <summary>Complete simulator state. Legacy cells-only data is not a complete snapshot.</summary>
public sealed record FireSimSnapshot(
    int Version,
    FireGrid Grid,
    uint Tick,
    FireSimParameters Parameters,
    uint Seed,
    ushort[] Cells,
    uint[] TransportFields,
    uint[] CompanionFields,
    uint[] TargetIds,
    uint[] SlotIds,
    FireSimMaterialAuthoritySnapshot MaterialAuthority,
    FireSimChange[] PendingChanges)
{
    public const int CurrentVersion = 1;
}

public sealed record FireSimMaterialAuthoritySnapshot(
    uint LastAttemptToken,
    FireSimMaterialIdentity[] KnownSlots,
    FireSimMaterialArchiveSnapshot[] Archives);

/// <summary>Persisted GPU-authored bytes; only complete validated restore may reconstitute archive authority.</summary>
public sealed record FireSimMaterialArchiveSnapshot(
    FireSimMaterialIdentity Identity, uint CaptureToken, int SourceCellIndex, uint PackedCell, uint Companion);

public enum FireSimSnapshotCapability { CompleteMaterialHistory, LegacyMaterialHistoryUnavailable }

public sealed record FireSimLegacySnapshot(uint Tick, ushort[] Cells, uint[] TransportFields);

public interface IFireSimSnapshotSimulator
{
    FireSimSnapshotCapability SnapshotCapability { get; }
    FireSimSnapshot CaptureSnapshot();
}

public sealed record FireSimSnapshotBuffers(
    ushort[] Cells, uint[] TransportFields, uint[] CompanionFields, uint[] TargetIds, uint[] SlotIds)
{
    public static FireSimSnapshotBuffers Allocate(int count) =>
        new(new ushort[count], new uint[count], new uint[count], new uint[count], new uint[count]);
}

/// <summary>Fill all five planes synchronously. Never retain the destination.
/// Throw on an incomplete read. The coordinator validates before use.</summary>
public interface IFireSimSnapshotWriter : IFireSimSnapshotBackend
{
    void ReadInto(FireSimSnapshotBuffers destination);
}

public interface IFireSimSnapshotBackend : IFireSimStepBackend
{
    FireGrid SnapshotGrid { get; }
    FireSimParameters SnapshotParameters { get; }
    uint SnapshotSeed { get; }
    FireSimSnapshotBuffers ReadSnapshotBuffers();
}
