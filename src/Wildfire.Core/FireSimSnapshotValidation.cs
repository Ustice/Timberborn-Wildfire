namespace Wildfire.Core;

public static class FireSimSnapshotValidation
{
    /// <summary>Obtain independent validated arrays, preserving validation for ordinary or external simulators.</summary>
    public static FireSimSnapshot CaptureIndependent(IFireSimSnapshotSimulator simulator)
    {
        if (simulator is null) throw new ArgumentNullException(nameof(simulator));
        return simulator is IFireSimValidatedSnapshotSimulator validated
            ? validated.CaptureValidatedSnapshot().Take()
            : ValidateAndClone(simulator.CaptureSnapshot());
    }

    // Packed fields use byte-sized enums. Cache declared membership once, avoiding boxed
    // reflection arguments for every active and archived cell in each complete validation.
    private static readonly bool[] MaterialClasses = ByteEnumValues(typeof(WildfireMaterialClass));
    private static readonly bool[] ContaminationBehaviors = ByteEnumValues(typeof(WildfireContaminationBehavior));

    private static bool[] ByteEnumValues(Type type) => Enumerable.Range(0, 256)
        .Select(value => Enum.IsDefined(type, (byte)value)).ToArray();

    /// <summary>Copy all mutable arrays, then validate the complete graph before any publication or allocation.</summary>
    public static FireSimSnapshot ValidateAndClone(FireSimSnapshot snapshot) => Validate(snapshot, true);

    // Only the coordinator can borrow a backend's buffers, under its synchronous capture guard.
    internal static void ValidateBorrowed(FireSimSnapshot snapshot) => Validate(snapshot, false);

    internal static FireSimSnapshot CopyForPlanning(FireSimSnapshot snapshot, FireSimSnapshotBuffers? planes,
        FireSimMaterialAuthoritySnapshot? checkedAuthority) => Validate(snapshot, true, planes, checkedAuthority);

    private static FireSimSnapshot Validate(FireSimSnapshot snapshot, bool clone, FireSimSnapshotBuffers? planes = null,
        FireSimMaterialAuthoritySnapshot? checkedAuthority = null)
    {
        if (snapshot is null) throw Invalid("Snapshot is missing.");
        if (snapshot.Version != FireSimSnapshot.CurrentVersion) throw Invalid("Unsupported complete snapshot version.");
        int count;
        try { count = checked(snapshot.Grid.Width * snapshot.Grid.Height * snapshot.Grid.Depth); }
        catch (OverflowException) { throw Invalid("Snapshot grid overflows cell capacity."); }
        if (snapshot.Grid.Width <= 0 || snapshot.Grid.Height <= 0 || snapshot.Grid.Depth <= 0 || count <= 0)
            throw Invalid("Snapshot grid dimensions must be positive.");
        var authority = snapshot.MaterialAuthority ?? throw Invalid("Complete material authority is missing; legacy data cannot supply it.");
        T[] Read<T>(T[]? values, int? length = null, T[]? destination = null)
        {
            if (values is null || length.HasValue && values.Length != length.Value)
                throw Invalid("Complete snapshot array is missing or has incorrect length.");
            if (!clone) return values;
            if (destination is null || destination.Length != values.Length) return (T[])values.Clone();
            // A synchronous writer can already have filled this exact plane.
            if (!ReferenceEquals(values, destination)) Array.Copy(values, destination, values.Length);
            return destination;
        }
        var copy = snapshot with
        {
            Cells = Read(snapshot.Cells, count, planes?.Cells),
            TransportFields = Read(snapshot.TransportFields, count, planes?.TransportFields),
            CompanionFields = Read(snapshot.CompanionFields, count, planes?.CompanionFields),
            TargetIds = Read(snapshot.TargetIds, count, planes?.TargetIds),
            SlotIds = Read(snapshot.SlotIds, count, planes?.SlotIds),
            PendingChanges = Read(snapshot.PendingChanges),
            MaterialAuthority = authority with { KnownSlots = Read(authority.KnownSlots), Archives = Read(authority.Archives) },
        };
        ValidateParameters(copy.Parameters);
        ValidatePackedFields(copy.CompanionFields, copy.TransportFields);
        if (!ReferenceEquals(authority, checkedAuthority)) ValidatePartition(copy);
        ValidatePending(copy.PendingChanges);
        return copy;
    }

    internal static void ValidatePending(ReadOnlySpan<FireSimChange> changes)
    {
        foreach (var change in changes)
        {
            if (change.MaterialHandoff is not null || change.CollectAsh.HasValue || change.ApplyCleanAshLimit.HasValue || change.WashOutAsh.HasValue)
                throw Invalid("Acknowledged inputs cannot be restored as queued ordinary changes.");
            // Out-of-grid ordinary inputs retain the existing queue's ignored-input semantics.
            FireSimGpuProtocol.EncodeChange(change with { CellIndex = 0 });
        }
    }

    private static void ValidatePackedFields(uint[] companions, uint[] transport)
    {
        uint usedTransportBits = 0;
        // Long contiguous runs of air, terrain and water share the same packed value.
        // Compare the entire word, so even one changed reserved bit forces validation.
        uint previous = 0;
        for (int cell = 0; cell < companions.Length; cell++)
        {
            uint companion = companions[cell];
            if (cell == 0 || companion != previous)
            {
                ValidateCompanion(companion);
                previous = companion;
            }
            usedTransportBits |= transport[cell];
        }
        if ((usedTransportBits & 0xffff0000u) != 0) throw Invalid("Transport field exceeds packed bits.");
    }

    private static void ValidatePartition(FireSimSnapshot snapshot)
    {
        var authority = snapshot.MaterialAuthority;
        var targets = snapshot.TargetIds;
        var slots = snapshot.SlotIds;
        var count = targets.Length;
        var partition = new HashSet<FireSimMaterialIdentity>(authority.KnownSlots.Length);
        for (int cell = 0; cell < count; cell++)
        {
            if ((targets[cell] | slots[cell]) == 0) continue;
            if (!partition.Add(Identity(targets[cell], slots[cell]))) throw Invalid("A material slot is active at multiple cells.");
        }
        HashSet<(uint, int)> origins = new();
        foreach (var archive in authority.Archives)
        {
            if (archive is null || !archive.Identity.IsOwned || archive.CaptureToken == 0 || archive.CaptureToken > authority.LastAttemptToken ||
                archive.SourceCellIndex < 0 || archive.SourceCellIndex >= count || archive.PackedCell > ushort.MaxValue)
                throw Invalid("Archive identity, origin, token or packed material is invalid.");
            ValidateCompanion(archive.Companion);
            if (!partition.Add(archive.Identity)) throw Invalid("Archived slots must be unique and inactive.");
            if (!origins.Add((archive.CaptureToken, archive.SourceCellIndex))) throw Invalid("One GPU capture cannot authorize two archived slots.");
        }
        // Each known slot must consume exactly one active or archived identity.
        foreach (var identity in authority.KnownSlots)
            if (!partition.Remove(identity)) throw Invalid("Known material slots must be owned, present and unique.");
        if (partition.Count != 0) throw Invalid("Known slots must exactly partition current active and inactive archived material.");
    }

    private static FireSimMaterialIdentity Identity(uint target, uint slot)
    {
        if ((target == 0) != (slot == 0)) throw Invalid("Unowned target and slot must both be zero.");
        return new(target, slot);
    }

    internal static void ValidateCompanion(uint companion)
    {
        if ((companion & 0xf0000000u) != 0 ||
            !MaterialClasses[companion & 255u] ||
            !ContaminationBehaviors[(companion >> 22) & 7u])
            throw Invalid("Companion field has unknown material or reserved bits.");
    }

    private static void ValidateParameters(FireSimParameters parameters)
    {
        float[] values = { parameters.VisualFireBaseIntensity, parameters.VisualFireHeatWeight,
            parameters.VisualSmokeBaseIntensity, parameters.VisualSmokeFuelWeight, parameters.VisualSmokeHeatWeight,
            parameters.AshPresentationBaseIntensity, parameters.AshPresentationFuelWeight, parameters.AshPresentationHeatWeight,
            parameters.VisualVisibilityHeatWeight, parameters.VisualVisibilitySmokeWeight, parameters.AshPresentationVisibilityWeight };
        if (values.Any(static value => float.IsNaN(value) || float.IsInfinity(value)) || parameters.FireFuelBurnDownPressureDenominator == 0)
            throw Invalid("Snapshot parameters must be finite with a positive fuel pressure denominator.");
    }

    private static ArgumentException Invalid(string message) => new(message, "snapshot");
}
