using System.Collections;
using System.Collections.ObjectModel;
using Slot = Wildfire.Timberborn.Mapping.TimberbornMaterialFootprintSlot;

namespace Wildfire.Timberborn.Mapping;

// Only this sealed copy proves both a complete local-to-world mapping and
// the Z, Y, X order used for fuel height and stable material slot assignment.
internal sealed class CapturedFootprint : ReadOnlyCollection<Slot>, ICollection
{
    private CapturedFootprint(Slot[] slots) : base(slots)
    {
        if (slots.Length > 1) Array.Sort(slots, CompareLocal);
        foreach (var slot in slots) HighestCellIndex = Math.Max(HighestCellIndex, slot.CellIndex);
    }

    // ReadOnlyCollection otherwise exposes the underlying array through SyncRoot.
    object ICollection.SyncRoot => this;
    internal int HighestCellIndex { get; }

    internal static CapturedFootprint ForBody(IEnumerable<Slot> footprint)
    {
        if (footprint is CapturedFootprint captured) return captured;
        var slots = footprint.ToArray();
        if (!Valid(slots)) throw new ArgumentException("Initial body requires a complete bijective native footprint.");
        return new(slots);
    }

    internal static IReadOnlyList<Slot> FromBlocks(IEnumerable<Slot> footprint)
    {
        var slots = footprint.ToArray();
        // A placement constraint can occupy space without contributing material.
        if (slots.Length == 0) return Array.AsReadOnly(slots);
        if (!Valid(slots)) throw new InvalidOperationException("Native footprint did not transform bijectively.");
        return new CapturedFootprint(slots);
    }

    internal static IReadOnlyList<Slot> ForWaterSource(IEnumerable<Slot> footprint)
    {
        if (footprint is CapturedFootprint captured) return captured;
        var slots = footprint.ToArray();
        if (!Valid(slots)) throw new ArgumentException("Water source requires a complete native footprint and identity.");
        return Array.AsReadOnly(slots);
    }

    private static bool Valid(Slot[] slots) =>
        slots.Length > 0 && Array.TrueForAll(slots, static slot => slot.CellIndex >= 0 &&
            slot.LocalCoordinates is { X: >= 0, Y: >= 0, Z: >= 0 }) && Unique(slots);

    // Independent projections preserve caller order and check coordinates
    // against the destination grid when the registry admits them.
    internal static IReadOnlyList<Slot> ForProjection(IEnumerable<Slot> footprint)
    {
        if (footprint is CapturedFootprint captured) return captured;
        var slots = footprint.ToArray();
        if (slots.Length == 0 || !Unique(slots))
            throw new ArgumentException("Projection requires a nonempty bijective footprint.", nameof(footprint));
        return Array.AsReadOnly(slots);
    }

    private static bool Unique(Slot[] slots)
    {
        if (slots.Length == 1) return true;
        var local = new HashSet<TimberbornCellCoordinates>();
        var world = new HashSet<int>();
        foreach (var slot in slots)
            if (!local.Add(slot.LocalCoordinates) || !world.Add(slot.CellIndex)) return false;
        return true;
    }

    internal static IReadOnlyList<Slot> InLocalOrder(IReadOnlyList<Slot> footprint)
    {
        if (footprint is CapturedFootprint || footprint.Count < 2) return footprint;
        var slots = footprint.ToArray();
        Array.Sort(slots, CompareLocal);
        return slots;
    }

    private static int CompareLocal(Slot left, Slot right)
    {
        var a = left.LocalCoordinates;
        var b = right.LocalCoordinates;
        int z = a.Z.CompareTo(b.Z);
        if (z != 0) return z;
        int y = a.Y.CompareTo(b.Y);
        return y != 0 ? y : a.X.CompareTo(b.X);
    }
}
