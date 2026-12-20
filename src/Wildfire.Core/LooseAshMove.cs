namespace Wildfire.Core;

// Move a complete loose deposit to bare ground. The caller supplies the
// footprint, terrain and occupancy tests for the current placement.
public readonly record struct LooseAshMove(int Source, int Destination, byte Units, byte Contamination, byte Bound)
{
    public FireSimChange Lift => new(Source, SetAsh: Bound, SetAshContamination: 0);
    public FireSimChange Drop => new(Destination, SetAsh: Units, SetAshContamination: Contamination);

    public static LooseAshMove? Plan(FireGrid grid, IReadOnlyList<uint> transport,
        int source, byte bound, Func<int, bool> openGround)
    {
        var ash = WildfireTransportFieldState.Unpack(transport[source]);
        if (ash.Source || ash.Ash <= bound || ash.Ash > 3 || bound > 1 ||
            (bound > 0 && ash.AshContamination != 0)) return null;
        var (x, y, z) = grid.FromIndex(source);
        // Search outward on the same terrace. Never move ash through a
        // floor or bury it in another pile with a different age or grade.
        for (int radius = 1; radius <= 8; radius++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                int dx = radius - Math.Abs(dy);
                if (TryTile(x - dx, y + dy) is { } left) return left;
                if (dx > 0 && TryTile(x + dx, y + dy) is { } right) return right;
            }
        }
        return null;

        LooseAshMove? TryTile(int tx, int ty)
        {
            if ((uint)tx >= grid.Width || (uint)ty >= grid.Height) return null;
            int target = grid.ToIndex(tx, ty, z);
            var field = WildfireTransportFieldState.Unpack(transport[target]);
            if (field.Source || field.Ash > 0 || !openGround(target)) return null;
            return new(source, target, (byte)(ash.Ash - bound), ash.AshContamination, bound);
        }
    }
}
