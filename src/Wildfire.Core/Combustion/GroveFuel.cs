#nullable enable
using System;

namespace Wildfire.Core
{
    public sealed class GroveExtent
    {
        public static readonly GroveExtent Standard = new GroveExtent(GroveFuel.Width, GroveFuel.Depth);
        public int Columns { get; }
        public int Rows { get; }
        public int Count { get; }

        public GroveExtent(int columns, int rows)
        {
            if (columns<3) throw new ArgumentOutOfRangeException(nameof(columns));
            if (rows<3) throw new ArgumentOutOfRangeException(nameof(rows));
            Columns=columns;
            Rows=rows;
            Count=checked(columns*rows);
        }
    }

    // One horizontal patch. Coordinates include the empty border, which is
    // sampled by the airflow solver but never contains combustible objects.
    public sealed class GroveFuel
    {
        public const int Width = 16, Depth = 8, Count = Width * Depth;
        public GroveExtent Extent { get; }
        private readonly TreeFuel?[] trees;
        private readonly float[] previous;
        private readonly byte[]? elevations;
        private bool started;

        public GroveFuel() : this(GroveExtent.Standard) {}

        private GroveFuel(GroveExtent extent)
        {
            Extent=extent;
            trees=new TreeFuel?[extent.Count];
            previous=new float[extent.Count];
        }

        public GroveFuel(ReadOnlySpan<byte> heights) : this(GroveExtent.Standard, heights) {}

        public GroveFuel(GroveExtent extent, ReadOnlySpan<byte> heights)
            : this(Validate(extent,heights.Length))
        {
            elevations=heights.ToArray();
        }

        private static GroveExtent Validate(GroveExtent extent, int count)
        {
            if (extent==null) throw new ArgumentNullException(nameof(extent));
            if (count!=extent.Count) throw new ArgumentException("Expected a height per tile.");
            return extent;
        }

        public TreeFuel? this[int index] => trees[index];

        public void SealSetup() => started=true;

        // The host has collected all the wood. A warm tree can leave with
        // its heat, but never silently turn damaged fuel into a full log yield.
        public void HarvestUnburned(int tile)
        {
            if (!started || trees[tile] is not { Damage: PineDamage.Intact, Rate: 0, Remaining: >0 })
                throw new InvalidOperationException("Expected an intact tree in an active grove.");
            trees[tile]=null;
        }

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
            if (x < 1 || x >= Extent.Columns-1 || z < 1 || z >= Extent.Rows-1)
                throw new ArgumentOutOfRangeException(nameof(x), "Grove requires an empty border.");
            int index = x + z * Extent.Columns;
            if (started) throw new InvalidOperationException("New trees join at the next incident.");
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

        public void Step(ReadOnlySpan<double> water, ReadOnlySpan<float> absorbed, int ignition = -1,
                         ReadOnlySpan<RootSupply> moistRoots = default)
        {
            if (water.Length != trees.Length || absorbed.Length != trees.Length ||
                (!moistRoots.IsEmpty && moistRoots.Length != trees.Length))
                throw new ArgumentException("Expected one sample per tile.");
            SealSetup();
            int stride=Extent.Columns;
            for (int i=0; i<trees.Length; i++)
                previous[i] = (float)(trees[i]?.Rate ?? 0);

            // Snapshot before updating so an ignition cannot travel several
            // tiles in one step depending on iteration order.
            for (int i=0; i<trees.Length; i++)
            {
                var tree = trees[i];
                if (tree == null) continue;
                float side = Facing(i,i-1)+Facing(i,i+1)+Facing(i,i-stride)+Facing(i,i+stride);
                float diagonal = Facing(i,i-stride-1)+Facing(i,i-stride+1)+Facing(i,i+stride-1)+Facing(i,i+stride+1);
                double spark = i == ignition ? 1 : 0;
                tree.Step(water[i], spark + absorbed[i] + CanopyHeat.Radiation(side, diagonal),
                          moistRoots.IsEmpty ? default : moistRoots[i]);
            }
        }
    }
}
