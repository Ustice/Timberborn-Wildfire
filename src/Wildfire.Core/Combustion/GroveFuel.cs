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
        public TreeFuel? this[int index] => trees[index];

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

        public void Step(ReadOnlySpan<double> water, ReadOnlySpan<float> absorbed, int ignition = -1)
        {
            if (water.Length != Count || absorbed.Length != Count)
                throw new ArgumentException("Expected one sample per tile.");
            for (int i=0; i<Count; i++)
                previous[i] = (float)(trees[i]?.Rate ?? 0);

            // Snapshot before updating so an ignition cannot travel several
            // tiles in one step depending on iteration order.
            for (int i=0; i<Count; i++)
            {
                var tree = trees[i];
                if (tree == null) continue;
                float side = previous[i-1]+previous[i+1]+previous[i-Width]+previous[i+Width];
                float diagonal = previous[i-Width-1]+previous[i-Width+1]+previous[i+Width-1]+previous[i+Width+1];
                double spark = i == ignition ? 1 : 0;
                tree.Step(water[i], spark + absorbed[i] + CanopyHeat.Radiation(side, diagonal));
            }
        }
    }
}
