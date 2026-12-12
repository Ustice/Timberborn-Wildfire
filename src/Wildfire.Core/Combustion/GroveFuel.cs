#nullable enable
using System;

namespace Wildfire.Core
{
    // One horizontal patch. Coordinates include the empty border, which is
    // sampled by the airflow solver but never contains combustible objects.
    public sealed class GroveFuel
    {
        public const int Width = 16, Depth = 8, Count = Width * Depth;
        private readonly TreeFuel?[] trees = new TreeFuel?[Count];
        private readonly float[] previous = new float[Count];
        private readonly byte[]? elevations;
        private bool started;

        public GroveFuel() {}

        public GroveFuel(ReadOnlySpan<byte> heights)
        {
            if (heights.Length!=Count) throw new ArgumentException("Expected a height per tile.");
            elevations=heights.ToArray();
        }

        public TreeFuel? this[int index] => trees[index];

        // The host can finish an actual harvest during setup. Once heat or
        // transfer packets are in flight, clearing needs a separate handoff.
        public void ClearBeforeStart(int tile)
        {
            if (started || trees[tile] is not { Damage: PineDamage.Intact, Heat: 0, Rate: 0 })
                throw new InvalidOperationException("Expected an untouched tree before the first fire step.");
            trees[tile]=null;
        }

        public void Plant(int x, int z) => Add(x, z, new TreeFuel());

        public void Restore(int x, int z, TreeFuelState state) => Add(x, z, new TreeFuel(state));

        private void Add(int x, int z, TreeFuel tree)
        {
            if (x < 1 || x >= Width-1 || z < 1 || z >= Depth-1)
                throw new ArgumentOutOfRangeException(nameof(x), "Grove requires an empty border.");
            int index = x + z * Width;
            if (trees[index] != null) throw new InvalidOperationException("Tile already occupied.");
            trees[index] = tree;
        }

        // Only the overlapping portion of the two crowns radiates directly
        // across a face or diagonal. Each spans two tiles. Rising air is separate.
        private float Facing(int tile, int source)
        {
            if (elevations==null) return previous[source];
            int offset=Math.Abs(elevations[source]-elevations[tile]);
            return offset==0 ? previous[source] : offset==1 ? .5f*previous[source] : 0;
        }

        public void Step(ReadOnlySpan<double> water, ReadOnlySpan<float> absorbed, int ignition = -1)
        {
            if (water.Length != Count || absorbed.Length != Count)
                throw new ArgumentException("Expected one sample per tile.");
            started=true;
            for (int i=0; i<Count; i++)
                previous[i] = (float)(trees[i]?.Rate ?? 0);

            // Snapshot before updating so an ignition cannot travel several
            // tiles in one step depending on iteration order.
            for (int i=0; i<Count; i++)
            {
                var tree = trees[i];
                if (tree == null) continue;
                float side = Facing(i,i-1)+Facing(i,i+1)+Facing(i,i-Width)+Facing(i,i+Width);
                float diagonal = Facing(i,i-Width-1)+Facing(i,i-Width+1)+Facing(i,i+Width-1)+Facing(i,i+Width+1);
                double spark = i == ignition ? 1 : 0;
                tree.Step(water[i], spark + absorbed[i] + CanopyHeat.Radiation(side, diagonal));
            }
        }
    }
}
