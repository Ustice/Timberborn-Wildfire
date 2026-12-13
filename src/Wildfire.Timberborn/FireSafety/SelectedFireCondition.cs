using Wildfire.Core;

namespace Wildfire.Timberborn.FireSafety;

/// <summary>Combustible material in a settled footprint, independent of native harvest yield or repair cost.</summary>
internal struct SelectedFireCondition
{
    public int Fuel { get; private set; }
    public int Capacity { get; private set; }
    private bool _water, _wetBase, _hot, _burningBase, _burningAbove, _upperMaterial, _upperFuel;

    public void Include(ushort cell, ushort definition, bool above)
    {
        int capacity = PackedCell.Fuel(definition);
        if (capacity == 0) return;
        int fuel = PackedCell.Fuel(cell);
        Capacity += capacity;
        Fuel += fuel;
        bool wet = PackedCell.Water(cell) > 0;
        bool burning = PackedCell.BurningLevel(cell) > 0;
        _water |= wet;
        _hot |= PackedCell.Heat(cell) > 0;
        if (above)
        {
            _upperMaterial = true;
            _upperFuel |= fuel > 0;
            _burningAbove |= burning;
        }
        else
        {
            _wetBase |= wet;
            _burningBase |= burning;
        }
    }

    public string? StatusKey(bool plant)
    {
        if (Capacity == 0 || Fuel > Capacity) return null;
        if (_burningBase) return "Wildfire.Condition.Burning";
        if (_burningAbove) return _wetBase ? "Wildfire.Condition.AboveWet" : "Wildfire.Condition.Above";
        if (_hot) return "Wildfire.Condition.Hot";
        if (Fuel == 0) return "Wildfire.Condition.Spent";
        if (_upperMaterial && !_upperFuel)
            return _wetBase ? "Wildfire.Condition.WetRemains" : "Wildfire.Condition.Remains";
        if (_wetBase) return "Wildfire.Condition.Wet";
        if (_water) return "Wildfire.Condition.Damp";
        if (Fuel < Capacity) return "Wildfire.Condition.Scorched";
        return plant ? "Wildfire.Condition.Dry" : null;
    }
}
