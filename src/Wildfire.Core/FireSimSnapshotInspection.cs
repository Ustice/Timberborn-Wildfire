namespace Wildfire.Core;

/// <summary>Read-only queries on complete state. Never exposes borrowed arrays.</summary>
public interface IFireSimSnapshotInspector : IFireSimSnapshotSimulator
{
    void RequireUnchanged(FireSimSnapshot expected);
    HashSet<uint> CaptureHotTargets(int minimumHeat);
}

public static class FireSimSnapshotInspection
{
    public static HashSet<uint> HotTargets(FireSimSnapshot simulation, int minimumHeat)
    {
        var hot = new HashSet<uint>();
        for (int index = 0; index < simulation.Cells.Length; index++)
            if (simulation.TargetIds[index] != 0 &&
                (PackedCell.BurningLevel(simulation.Cells[index]) > 0 || PackedCell.Heat(simulation.Cells[index]) >= minimumHeat))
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
            !actual.MaterialAuthority.KnownSlots.ToHashSet().SetEquals(expected.MaterialAuthority.KnownSlots) ||
            !OrderedArchives(actual).SequenceEqual(OrderedArchives(expected)))
            throw new ArgumentException("New backend did not preserve the complete prepared snapshot.");
    }

    private static IEnumerable<FireSimMaterialArchiveSnapshot> OrderedArchives(FireSimSnapshot snapshot) =>
        snapshot.MaterialAuthority.Archives.OrderBy(archive => archive.Identity.TargetId).ThenBy(archive => archive.Identity.SlotId);
}
