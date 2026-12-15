using Wildfire.Core;

namespace Wildfire.Timberborn.Simulation;

/// <summary>Transient upload data. Only the coordinator survives GPU initialization.</summary>
internal sealed class TimberbornFireUpload
{
    internal FireSimStepCoordinator Step { get; }
    internal uint[] Cells { get; }
    internal uint[] Transport { get; }
    internal uint[] Targets { get; }
    internal uint[] Slots { get; }
    internal uint[] Companions { get; }
    internal uint Seed { get; }
    internal bool Restored { get; }

    internal static TimberbornFireUpload Restore(FireSimSnapshot snapshot) => new(snapshot);

    private TimberbornFireUpload(FireSimSnapshot snapshot)
    {
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        // The coordinator takes an independent, validated copy before any GPU allocation.
        // Keep packed words intact and retain saved slot IDs even after a relocation.
        Step = new(snapshot, snapshot.Grid.CellCount, out var planes);
        Cells = Widen(planes.Cells);
        Transport = planes.TransportFields;
        Targets = planes.TargetIds;
        Slots = planes.SlotIds;
        Companions = planes.CompanionFields;
        Seed = snapshot.Seed;
        Restored = true;
    }

    internal static TimberbornFireUpload Fresh(FireGrid grid, ReadOnlySpan<ushort> initialCells,
        ReadOnlySpan<WildfireMaterialField> materialFields)
    {
        if (grid.CellCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(grid), grid, "Fire grid dimensions must produce at least one cell.");
        if (initialCells.Length != grid.CellCount)
            throw new ArgumentException($"Initial cell count {initialCells.Length} must match grid cell count {grid.CellCount}.",
                nameof(initialCells));
        if (!materialFields.IsEmpty && materialFields.Length != grid.CellCount)
            throw new ArgumentException($"Material field count {materialFields.Length} must match grid cell count {grid.CellCount}.",
                nameof(materialFields));
        return new(initialCells, materialFields);
    }

    private TimberbornFireUpload(ReadOnlySpan<ushort> cells, ReadOnlySpan<WildfireMaterialField> materials)
    {
        int count = cells.Length;
        Cells = Widen(cells);
        Transport = new uint[count];
        Targets = new uint[count];
        Slots = new uint[count];
        Companions = new uint[count];
        if (materials.IsEmpty)
        {
            Step = new(count, count);
            return;
        }

        var owners = new FireSimMaterialIdentity[count];
        for (int i = 0; i < count; i++)
        {
            Companions[i] = materials[i].State.Pack();
            uint target = materials[i].TargetId;
            if (target == 0) continue;
            Targets[i] = target;
            Slots[i] = (uint)i + 1;
            owners[i] = new(target, Slots[i]);
        }
        Step = new(count, count, owners);
    }

    private static uint[] Widen(ReadOnlySpan<ushort> cells)
    {
        var words = new uint[cells.Length];
        for (int i = 0; i < cells.Length; i++) words[i] = cells[i];
        return words;
    }
}
