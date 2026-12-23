using Wildfire.Core;

namespace Wildfire.Timberborn.Mapping;

public readonly record struct TimberbornMappedCell(int CellIndex, ushort PackedCell);

public sealed class TimberbornFireCellMapper
{
    public const ushort EmptyCell = 0x0000;

    public ushort[] CreateInitialCells(FireGrid grid, IEnumerable<TimberbornCellSource> sources)
    {
        var occupied = Collect<PhysicalCell>(grid, sources);
        var cells = new ushort[grid.CellCount];
        foreach (var (index, cell) in occupied)
        {
            cells[index] = cell.Pack();
        }

        return cells;
    }

    public IReadOnlyList<FireSimChange> CreateSetCellChanges(FireGrid grid, IEnumerable<TimberbornCellSource> sources)
    {
        return CreateMappedCells(grid, sources)
            .Select(static cell => new FireSimChange(cell.CellIndex, SetCell: cell.PackedCell))
            .ToArray();
    }

    public IReadOnlyList<TimberbornMappedCell> CreateMappedCells(FireGrid grid, IEnumerable<TimberbornCellSource> sources)
    {
        // Sparse changes must include explicit clears in grid order. Dense imports need neither sort nor copy.
        return Collect<PhysicalCell>(grid, sources)
            .OrderBy(static entry => entry.Key)
            .Select(static entry => new TimberbornMappedCell(entry.Key, entry.Value.Pack()))
            .ToArray();
    }

    public WildfireMaterialField[] CreateMaterialFields(FireGrid grid, IEnumerable<TimberbornCellSource> sources)
    {
        var occupied = Collect<CompanionCell>(grid, sources);
        var fields = new WildfireMaterialField[grid.CellCount];
        Array.Fill(fields, WildfireMaterialField.Empty);
        foreach (var (index, cell) in occupied)
        {
            fields[index] = cell.ToField();
        }

        return fields;
    }

    private static Dictionary<int, TCell> Collect<TCell>(FireGrid grid, IEnumerable<TimberbornCellSource> sources)
        where TCell : struct, ICell
    {
        if (sources is null)
        {
            throw new ArgumentNullException(nameof(sources));
        }

        var cells = new Dictionary<int, TCell>();
        foreach (var source in sources)
        {
            var (x, y, z) = source.Coordinates;
            int index = grid.ToIndex(x, y, z);
            cells.TryGetValue(index, out var cell);
            cell.Include(source);
            cells[index] = cell;
        }

        return cells;
    }

    private interface ICell
    {
        void Include(in TimberbornCellSource source);
    }

    private enum Priority : byte { None, Terrain, Resource, Building }

    private struct PhysicalCell : ICell
    {
        private Priority _priority;
        private int _fuel;
        private int _flammability;
        private int _water;
        private int _storedFuel;
        private int _storedFlammability;

        public void Include(in TimberbornCellSource source)
        {
            _water = Math.Max(_water, Math.Max(source.Terrain?.Wetness ?? 0, source.Water?.Water ?? 0));
            if (source.Terrain is { IsSolid: true })
            {
                Consider(Priority.Terrain, 0, 0);
            }

            if (source.Resource is { } resource)
            {
                int fuel = Math.Min(15, (int)resource.Fuel);
                int flammability = Math.Min(3, (int)resource.Flammability);
                Consider(Priority.Resource, fuel, flammability);
                if (source.MaterialClass == WildfireMaterialClass.Storage)
                {
                    _storedFuel = Math.Min(15, _storedFuel + fuel);
                    _storedFlammability = Math.Max(_storedFlammability, flammability);
                }
            }

            if (source.Building is { Kind: TimberbornBuildingMaterialKind.NonBurnable })
            {
                Consider(Priority.Building, TimberbornBuildingAdapter.NonBurnableFuel,
                    TimberbornBuildingAdapter.NonBurnableFlammability);
            }
            else if (source.Building is { } building)
            {
                Consider(Priority.Building, Math.Min(15, (int)building.Fuel), Math.Min(3, (int)building.Flammability));
            }
        }

        private void Consider(Priority priority, int fuel, int flammability)
        {
            if (priority > _priority ||
                (priority == _priority && (fuel > _fuel || (fuel == _fuel && flammability > _flammability))))
            {
                _priority = priority;
                _fuel = fuel;
                _flammability = flammability;
            }
        }

        public readonly ushort Pack()
        {
            // Only buildings combine their body with their contents. Loose goods compete for the cell.
            bool building = _priority == Priority.Building;
            return PackedCell.Pack(
                fuel: building ? Math.Min(15, _fuel + _storedFuel) : _fuel,
                heat: 0,
                flammability: building ? Math.Max(_flammability, _storedFlammability) : _flammability,
                water: Math.Min(3, _water),
                terrain: _priority == Priority.None ? 0 : 1,
                burningLevel: 0);
        }
    }

    private struct CompanionCell : ICell
    {
        private WildfireMaterialClass _material;
        private Priority _materialPriority;
        private uint _materialId;
        private Priority _targetPriority;
        private uint _targetId;
        private byte _soilContamination;

        public void Include(in TimberbornCellSource source)
        {
            var priority = source switch
            {
                { Building: not null } => Priority.Building,
                { Resource: not null } or { Water: not null } => Priority.Resource,
                { Terrain.IsSolid: true } => Priority.Terrain,
                _ => Priority.None,
            };
            _soilContamination = Math.Max(_soilContamination, source.Terrain?.SoilContamination ?? 0);

            // At equal priority the material prefers the highest ID, but damage stays with
            // the first nonzero target. A material can also exist without a target.
            uint id = source.CompanionTargetId;
            if (source.MaterialClass != WildfireMaterialClass.Empty &&
                (_material == WildfireMaterialClass.Empty || priority > _materialPriority ||
                    (priority == _materialPriority && id > _materialId)))
            {
                _material = source.MaterialClass;
                _materialPriority = priority;
                _materialId = id;
            }

            if (id != 0 && (_targetId == 0 || priority > _targetPriority))
            {
                _targetId = id;
                _targetPriority = priority;
            }
        }

        public readonly WildfireMaterialField ToField()
        {
            var profile = WildfireMaterialFieldSchema.Default.Lookup(_material);
            var state = WildfireMaterialFieldState.FromMaterialProfile(profile);
            return new WildfireMaterialField(_targetId, state with { SoilContamination = _soilContamination });
        }
    }
}
