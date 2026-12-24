using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

/// <summary>
/// Desired unowned material underneath native contributors. This contains no initial or current
/// wetness, heat, ash, stock or burn history. Environmental field updates have a separate boundary.
/// </summary>
public sealed class TimberbornMaterialBaseline
{
    private static readonly FireSimBaselineDefinition[] Definitions =
    {
        FireSimBaselineDefinition.Empty, FireSimBaselineDefinition.SolidTerrain, FireSimBaselineDefinition.OpenSoil,
        FireSimBaselineDefinition.Water, FireSimBaselineDefinition.Badwater
    };
    private static readonly byte Solid = Encode(FireSimBaselineDefinition.SolidTerrain);
    private static readonly byte Soil = Encode(FireSimBaselineDefinition.OpenSoil);
    private static readonly byte Water = Encode(FireSimBaselineDefinition.Water);
    private static readonly byte Badwater = Encode(FireSimBaselineDefinition.Badwater);

    private static byte Encode(FireSimBaselineDefinition material)
    {
        int code = Array.IndexOf(Definitions, material);
        if (code < 0) throw new ArgumentException("Baseline requires a canonical material definition.", nameof(material));
        return checked((byte)code);
    }

    // Planning visits every grid cell. One byte per cell avoids hash lookups and
    // keeps even predominantly empty world domains smaller than dense definitions.
    private readonly byte[] _cells;
    internal ReadOnlySpan<byte> Codes => _cells;

    public TimberbornMaterialBaseline(FireGrid grid, IEnumerable<KeyValuePair<int, FireSimBaselineDefinition>> cells)
    {
        if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0)
            throw new ArgumentOutOfRangeException(nameof(grid));
        _ = checked(grid.Width * grid.Height * grid.Depth);
        if (cells is null) throw new ArgumentNullException(nameof(cells));
        var copied = new byte[grid.CellCount];
        var seen = new HashSet<int>();
        foreach (var entry in cells)
        {
            grid.FromIndex(entry.Key);
            if (!seen.Add(entry.Key))
                throw new ArgumentException("Each baseline cell must have one definition.", nameof(cells));
            copied[entry.Key] = Encode(entry.Value);
        }
        Grid = grid;
        _cells = copied;
    }

    // The native capture has already checked bounds, disjoint solid/soil geometry
    // and non-overlapping water columns. Only water against terrain remains to check.
    internal static TimberbornMaterialBaseline FromEnvironment(TimberbornInitialEnvironmentCapture capture) =>
        new(capture);

    private TimberbornMaterialBaseline(TimberbornInitialEnvironmentCapture capture)
    {
        Grid = capture.Grid;
        _cells = new byte[Grid.CellCount];
        capture.WriteSolids(_cells, Solid);
        foreach (var sample in capture.SoilSurfaces) _cells[sample.CellIndex] = Soil;
        foreach (var contact in capture.ReadContacts())
        {
            ref byte cell = ref _cells[contact.CellIndex];
            if (cell == Solid)
                throw new ArgumentException("Positive native liquid overlaps solid geometry.", nameof(capture));
            if (cell != Soil) cell = contact.Contamination > 0 ? Badwater : Water;
        }
    }

    public FireGrid Grid { get; }

    // A material scan ignores heat, fuel, ash and wetness. Compare the
    // static bits directly against the canonical definition for this code.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool MatchesStaticMaterial(int cellIndex, ushort cell, uint companion)
    {
        const uint staticCell = 0x1300u;
        const uint staticCompanion = FireSimMaterialHandoffProtocol.CompanionMaterialMask & ~0xf000u;
        ref readonly var baseline = ref Definitions[_cells[cellIndex]];
        return ((cell ^ baseline.PackedMaterial) & staticCell) == 0 &&
            ((companion ^ baseline.CompanionMaterial) & staticCompanion) == 0;
    }

    public FireSimBaselineDefinition GetCell(int cellIndex)
    {
        if ((uint)cellIndex >= (uint)_cells.Length)
            throw new ArgumentOutOfRangeException(nameof(cellIndex), "Index must be inside the fire grid.");
        return Definitions[_cells[cellIndex]];
    }
}
