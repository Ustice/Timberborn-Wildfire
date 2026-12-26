using Wildfire.Core;

namespace Wildfire.Timberborn.Beavers;

public readonly record struct TimberbornBeaverFireGridCoordinates(int X, int Y, int Z);

public sealed record TimberbornBeaverPositionSnapshot(
    bool IsAvailable,
    IReadOnlyList<TimberbornBeaverPositionSample> Beavers,
    int SkippedNoPositionApiCount,
    string UnavailableReason)
{
    public static TimberbornBeaverPositionSnapshot Available(IReadOnlyList<TimberbornBeaverPositionSample> beavers)
    {
        return new TimberbornBeaverPositionSnapshot(
            IsAvailable: true,
            Beavers: beavers ?? throw new ArgumentNullException(nameof(beavers)),
            SkippedNoPositionApiCount: 0,
            UnavailableReason: "none");
    }

    public static TimberbornBeaverPositionSnapshot Unavailable(string reason)
    {
        return new TimberbornBeaverPositionSnapshot(
            IsAvailable: false,
            Beavers: Array.Empty<TimberbornBeaverPositionSample>(),
            SkippedNoPositionApiCount: 1,
            UnavailableReason: string.IsNullOrWhiteSpace(reason) ? "position_missing" : reason);
    }
}

public readonly record struct TimberbornBeaverPositionSample(
    string BeaverId,
    int X,
    int Y,
    int Z,
    float WorldX = 0f,
    float WorldY = 0f,
    float WorldZ = 0f);

// One horizontal layer per resident. Preserve the provider's order and
// keep each footprint valid for as long as its exposure snapshot lives.
internal readonly record struct BeaverNeighborhood(
    TimberbornBeaverPositionSample Beaver,
    IReadOnlyList<int> CellIndices)
{
    internal static void Collect(FireGrid grid, TimberbornBeaverPositionSnapshot positions,
        List<BeaverNeighborhood> destination)
    {
        var residents = positions.Beavers;
        for (int i = 0; i < residents.Count; i++)
        {
            var resident = residents[i];
            var cells = CellsAround(grid, resident.X, resident.Y, resident.Z);
            if (cells.Count > 0) destination.Add(new(resident, cells));
        }
    }

    private const int Radius = 1;
    private const int Width = 2 * Radius + 1;

    internal static IReadOnlyList<int> CellsAround(FireGrid grid, int x, int y, int z)
    {
        if ((uint)z >= grid.Depth) return Array.Empty<int>();
        var cells = new int[Width * Width];
        int count = WriteCells(grid, x, y, z, cells);
        if (count != cells.Length) Array.Resize(ref cells, count);
        return cells;
    }

    // Waiting places use the same footprint as resident exposure. No
    // snapshot escapes the search, so reuse stack space for the indices.
    internal static bool Breathable(FireGrid grid, IReadOnlyList<uint> transport, int x, int y, int z)
    {
        if (transport.Count != grid.CellCount || (uint)x >= grid.Width ||
            (uint)y >= grid.Height || (uint)z >= grid.Depth) return false;
        Span<int> cells = stackalloc int[Width * Width];
        int count = WriteCells(grid, x, y, z, cells);
        for (int i = 0; i < count; i++)
            if (ResidentAir.From(WildfireTransportFieldState.Unpack(transport[cells[i]])).HasExposure)
                return false;
        return true;
    }

    private static int WriteCells(FireGrid grid, int x, int y, int z, Span<int> cells)
    {
        int count = 0;
        for (int dx = -Radius; dx <= Radius; dx++)
        {
            if ((uint)(x + dx) >= grid.Width) continue;
            for (int dy = -Radius; dy <= Radius; dy++)
            {
                if ((uint)(y + dy) < grid.Height)
                    cells[count++] = grid.ToIndex(x + dx, y + dy, z);
            }
        }
        return count;
    }
}
