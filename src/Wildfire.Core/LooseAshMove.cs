namespace Wildfire.Core;

// Move a complete loose deposit off a new site. The caller supplies the
// footprint, terrain and occupancy tests for the current placement.
public readonly record struct LooseAshMove(int Source, int Destination, byte DestinationUnits, byte Contamination, byte Bound)
{
    public FireSimChange Lift => new(Source, SetAsh: Bound, SetAshContamination: 0);
    public FireSimChange Drop => new(Destination, SetAsh: DestinationUnits, SetAshContamination: Contamination);

    public static LooseAshMove? Plan(FireGrid grid, IReadOnlyList<uint> transport,
        int source, byte bound, Func<int, bool> openGround, Func<int, bool> canCombine)
    {
        var ash = WildfireTransportFieldState.Unpack(transport[source]);
        if (ash.Source || ash.Ash <= bound || ash.Ash > 3 || bound > 1 ||
            (bound > 0 && ash.AshContamination != 0)) return null;
        var (x, y, z) = grid.FromIndex(source);
        // Prefer a separate pile, even when a compatible one is closer.
        int units = ash.Ash - bound;
        LooseAshMove? fallback = null;
        for (int radius = 1; radius <= 8; radius++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                int dx = radius - Math.Abs(dy);
                if (TryTile(x - dx, y + dy) is { } left) return left;
                if (dx > 0 && TryTile(x + dx, y + dy) is { } right) return right;
            }
        }
        return fallback;

        LooseAshMove? TryTile(int tx, int ty)
        {
            if ((uint)tx >= grid.Width || (uint)ty >= grid.Height) return null;
            int target = grid.ToIndex(tx, ty, z);
            var field = WildfireTransportFieldState.Unpack(transport[target]);
            if (field.Source || field.Ash + units > 3) return null;
            if (field.Ash == 0)
                return openGround(target) ? new(source, target, (byte)units, ash.AshContamination, bound) : null;
            if (!fallback.HasValue && field.AshContamination == ash.AshContamination &&
                canCombine(target) && openGround(target))
                fallback = new(source, target, (byte)(field.Ash + units), ash.AshContamination, bound);
            return null;
        }
    }
}
