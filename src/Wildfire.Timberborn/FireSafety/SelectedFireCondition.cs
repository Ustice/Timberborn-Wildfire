using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Combustible material in a settled footprint, independent of native harvest yield or repair cost.</summary>
internal struct SelectedFireCondition
{
    public int Fuel { get; private set; }
    public int Capacity { get; private set; }
    private bool _wetBase, _dryBase, _hot, _burningBase, _burningAbove;
    private bool _upperMaterial, _upperFuel, _wetAbove;
    // A shared tile has a reliable location and heat reading, but its fuel
    // combines the building and its contents.
    public bool IncludesStock { get; private set; }
    private bool PartlyWet => _wetBase && _dryBase;

    public void Include(ushort cell, ushort definition, bool above, bool sharedStorage = false)
    {
        IncludesStock |= sharedStorage;
        int capacity = PackedCell.Fuel(definition);
        if (capacity == 0) return;
        int fuel = PackedCell.Fuel(cell);
        Capacity += capacity;
        Fuel += fuel;
        bool wet = PackedCell.Water(cell) > 0;
        bool burning = PackedCell.HasBurningFuel(cell);
        _hot |= PackedCell.Heat(cell) > 0;
        if (above)
        {
            _upperMaterial = true;
            _upperFuel |= fuel > 0;
            _wetAbove |= fuel > 0 && wet;
            _burningAbove |= burning;
        }
        else
        {
            _dryBase |= fuel > 0 && !wet;
            _wetBase |= fuel > 0 && wet;
            _burningBase |= burning;
        }
    }

    public string? SparkKey(NaturalIgnitionCandidate? source)
    {
        if (_hot || _burningAbove || _burningBase || source is not { } candidate ||
            PackedCell.Heat(candidate.Cell) > 0 || PackedCell.BurningLevel(candidate.Cell) > 0) return null;
        bool workshop = candidate.Kind == NaturalIgnitionKind.FireUsingBuilding;
        return candidate.Condition switch
        {
            SparkCondition.Eligible => workshop ? "Wildfire.Spark.Workshop" : "Wildfire.Spark.Dead",
            SparkCondition.Inactive when workshop => "Wildfire.Spark.Idle",
            SparkCondition.MoistGround => "Wildfire.Spark.Irrigated",
            SparkCondition.WetFuel => "Wildfire.Spark.Wet",
            _ => null
        };
    }

    public string? StatusKey(bool plant)
    {
        if (Capacity == 0 || Fuel > Capacity) return null;
        if (_burningBase) return PartlyWet ? "Wildfire.Condition.BurningPartlyWet" : "Wildfire.Condition.Burning";
        if (_burningAbove && PartlyWet) return "Wildfire.Condition.AbovePartlyWet";
        if (_burningAbove) return _wetBase ? "Wildfire.Condition.AboveWet" : "Wildfire.Condition.Above";
        if (_hot) return "Wildfire.Condition.Hot";
        if (IncludesStock) return null;
        if (Fuel == 0) return "Wildfire.Condition.Spent";
        if (!_dryBase && !_wetBase && _upperFuel) return "Wildfire.Condition.BaseSpent";
        if (PartlyWet)
            return _upperMaterial && !_upperFuel ? "Wildfire.Condition.PartlyWetRemains" : "Wildfire.Condition.PartlyWet";
        if (_upperMaterial && !_upperFuel)
            return _wetBase ? "Wildfire.Condition.WetRemains" : "Wildfire.Condition.Remains";
        if (_wetBase) return "Wildfire.Condition.Wet";
        if (_wetAbove) return "Wildfire.Condition.Damp";
        if (Fuel < Capacity) return "Wildfire.Condition.Scorched";
        return plant ? "Wildfire.Condition.Dry" : null;
    }
}
