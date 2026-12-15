namespace Wildfire.Core;

/// <summary>Read-only queries on complete state. Never exposes borrowed arrays.</summary>
public interface IFireSimSnapshotInspector : IFireSimSnapshotSimulator
{
    void RequireUnchanged(FireSimSnapshot expected);
    HashSet<uint> CaptureHotTargets(int minimumHeat);
}

public static class FireSimSnapshotInspection
{
    internal static bool IsHot(ushort cell, int minimumHeat) =>
        PackedCell.BurningLevel(cell) > 0 || PackedCell.Heat(cell) >= minimumHeat;

    public static HashSet<uint> HotTargets(FireSimSnapshot simulation, int minimumHeat)
    {
        var hot = new HashSet<uint>();
        for (int index = 0; index < simulation.Cells.Length; index++)
            if (simulation.TargetIds[index] != 0 && IsHot(simulation.Cells[index], minimumHeat))
                hot.Add(simulation.TargetIds[index]);
        return hot;
    }

    // Both snapshots must have passed structural validation. Collection ordering is meaningful only
    // for cells and pending commands; known identities and archives are sets keyed by material identity.
    public static void RequireUnchanged(FireSimSnapshot expected, FireSimSnapshot actual)
    {
        if (actual.Version != expected.Version || actual.Grid != expected.Grid || actual.Tick != expected.Tick ||
            actual.Parameters != expected.Parameters || actual.Seed != expected.Seed ||
            !actual.Cells.AsSpan().SequenceEqual(expected.Cells) || !actual.CompanionFields.AsSpan().SequenceEqual(expected.CompanionFields) ||
            !actual.TransportFields.AsSpan().SequenceEqual(expected.TransportFields) || !actual.TargetIds.AsSpan().SequenceEqual(expected.TargetIds) ||
            !actual.SlotIds.AsSpan().SequenceEqual(expected.SlotIds) || !actual.PendingChanges.SequenceEqual(expected.PendingChanges) ||
            actual.MaterialAuthority.LastAttemptToken != expected.MaterialAuthority.LastAttemptToken ||
            !SameAuthority(actual.MaterialAuthority, expected.MaterialAuthority))
            throw new ArgumentException("New backend did not preserve the complete prepared snapshot.");
    }

    private static bool SameAuthority(FireSimMaterialAuthoritySnapshot actual, FireSimMaterialAuthoritySnapshot expected)
    {
        // Coordinator captures already have the same order. External snapshots need not.
        if (!actual.KnownSlots.AsSpan().SequenceEqual(expected.KnownSlots) &&
            !actual.KnownSlots.ToHashSet().SetEquals(expected.KnownSlots)) return false;
        return actual.Archives.AsSpan().SequenceEqual(expected.Archives) ||
            OrderedArchives(actual).SequenceEqual(OrderedArchives(expected));
    }

    private static IEnumerable<FireSimMaterialArchiveSnapshot> OrderedArchives(FireSimMaterialAuthoritySnapshot authority) =>
        authority.Archives.OrderBy(archive => archive.Identity.TargetId).ThenBy(archive => archive.Identity.SlotId);
}
