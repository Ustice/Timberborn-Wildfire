using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public sealed partial class TimberbornInitialEnvironmentCapture
{
    private abstract class CapturedTerrain
    {
        protected CapturedTerrain(FireGrid grid, TimberbornWorldDomain? domain)
        {
            Grid = grid;
            OwnedDomain = domain;
        }

        internal FireGrid Grid { get; }
        internal TimberbornWorldDomain? OwnedDomain { get; }
        internal abstract IReadOnlyList<int> Indices { get; }
        internal abstract bool Contains(int cell);
        internal virtual bool SameSolids(CapturedTerrain other) => Indices.SequenceEqual(other.Indices);
        internal virtual void WriteSolids(Span<byte> destination, byte code)
        {
            foreach (int i in Indices) destination[i] = code;
        }
    }

    // The native reader has already packed and checked each column. Keep
    // the bits through planning. Only callers asking for ordered indices
    // need a second representation, even after an excavation.
    private sealed class ColumnTerrain : CapturedTerrain
    {
        private readonly uint[] _words;
        private readonly int _area;
        private readonly int _perColumn;
        private readonly int _depth;
        private readonly Lazy<IReadOnlyList<int>> _indices;

        internal ColumnTerrain(TimberbornWorldDomain domain, List<uint> words) : base(domain.WorldGrid, domain)
        {
            var terrain = domain.TerrainGrid;
            _area = terrain.Width * terrain.Height;
            _depth = terrain.Depth;
            _perColumn = 1 + (_depth - 1) / TerrainColumnBits.Width;
            if (words.Count != _area * _perColumn) throw new ArgumentException("Incomplete native terrain.");
            _words = words.ToArray();
            int top = _depth % TerrainColumnBits.Width;
            if (top != 0)
                for (int i = _perColumn - 1; i < _words.Length; i += _perColumn)
                    if ((_words[i] >> top) != 0) throw new ArgumentException("Solid exceeds native terrain depth.");
            _indices = new(() => new PublishedRows<int>(TerrainColumnBits.Expand(terrain, _words).ToArray()));
        }

        internal override IReadOnlyList<int> Indices => _indices.Value;
        internal override bool SameSolids(CapturedTerrain other) => other is ColumnTerrain columns
            ? _words.AsSpan().SequenceEqual(columns._words) : base.SameSolids(other);

        internal override bool Contains(int cell)
        {
            int z = cell / _area;
            if (z >= _depth) return false;
            uint word = _words[(cell % _area) * _perColumn + z / TerrainColumnBits.Width];
            return (word & (1u << (z % TerrainColumnBits.Width))) != 0;
        }

        internal override void WriteSolids(Span<byte> destination, byte code)
        {
            int input = 0;
            for (int xy = 0; xy < _area; xy++)
            for (int z = 0; z < _depth; z += TerrainColumnBits.Width)
            {
                int cell = xy + z * _area;
                for (uint bits = _words[input++]; bits != 0; bits >>= 1, cell += _area)
                    if ((bits & 1) != 0) destination[cell] = code;
            }
        }
    }

    private sealed class IndexedTerrain : CapturedTerrain
    {
        private readonly int[] _solid;
        private readonly System.Collections.BitArray? _occupied;

        internal IndexedTerrain(FireGrid grid, TimberbornWorldDomain? ownedDomain, IEnumerable<int> indices)
            : base(grid, ownedDomain)
        {
            if (grid.Width <= 0 || grid.Height <= 0 || grid.Depth <= 0) throw new ArgumentOutOfRangeException(nameof(grid));
            _ = checked(grid.Width * grid.Height * grid.Depth);
            // Independent and synthetic sources may be sparse or unordered.
            var solid = indices.ToArray();
            for (int i = 1; i < solid.Length; i++)
                if (solid[i] < solid[i - 1])
                {
                    Array.Sort(solid);
                    break;
                }
            // Bound the support index by the size of the solid list. Very sparse
            // grids can search that sorted list directly without a grid allocation.
            if ((grid.CellCount - 1) / 32 < solid.Length)
                _occupied = new(grid.CellCount);
            for (int index = 0; index < solid.Length; index++)
            {
                int cell = solid[index];
                grid.FromIndex(cell);
                if (index > 0 && cell == solid[index - 1]) throw new ArgumentException("Duplicate native geometry.");
                if (ownedDomain is not null && cell / (grid.Width * grid.Height) >= ownedDomain.TerrainGrid.Depth)
                    throw new ArgumentException("Native solid geometry exceeds its captured terrain domain.");
                _occupied?.Set(cell, true);
            }
            Indices = new PublishedRows<int>(solid);
            _solid = solid;
        }
        internal override IReadOnlyList<int> Indices { get; }
        internal override bool Contains(int cell) => _occupied?[cell] ?? Array.BinarySearch(_solid, cell) >= 0;
    }
}
