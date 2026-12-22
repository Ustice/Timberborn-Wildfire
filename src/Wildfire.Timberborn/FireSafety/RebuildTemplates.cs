using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.FireSafety;

internal enum RebuildKind { Unsupported, HaulingPost, Storage, Housing, Platform, Shaft, Workshop, Geothermal }

// A template defines which state can be carried into a replacement.
// Occupancy, stock and wiring are live checks, independent of this list.
internal static class RebuildTemplates
{
    internal static RebuildKind Classify(string template) => template switch
    {
        "Bakery.Folktails" or "Grill.Folktails" or "Herbalist.Folktails" => RebuildKind.Workshop,
        "GeothermalEngine.Folktails" or "GeothermalEngine.IronTeeth" => RebuildKind.Geothermal,
        _ when IsPoweredWorkshop(template) => RebuildKind.Workshop,
        "HaulingPost.Folktails" or "HaulingPost.IronTeeth" => RebuildKind.HaulingPost,
        "SmallWarehouse.Folktails" or "MediumWarehouse.Folktails" or "LargeWarehouse.Folktails" or
        "SmallWarehouse.IronTeeth" or "MediumWarehouse.IronTeeth" or "LargeWarehouse.IronTeeth" or
        "SmallPile.Folktails" or "LargePile.Folktails" or
        "SmallIndustrialPile.IronTeeth" or "LargeIndustrialPile.IronTeeth" => RebuildKind.Storage,
        "MiniLodge.Folktails" or "Lodge.Folktails" or "DoubleLodge.Folktails" or "TripleLodge.Folktails" or
        "Barrack.IronTeeth" or "LargeBarrack.IronTeeth" or "Rowhouse.IronTeeth" or "LargeRowhouse.IronTeeth"
            => RebuildKind.Housing,
        "Platform.Folktails" or "Platform.IronTeeth" => RebuildKind.Platform,
        "PowerShaft.Folktails" or "PowerShaft.IronTeeth" or
        "VerticalPowerShaft.Folktails" or "VerticalPowerShaft.IronTeeth" => RebuildKind.Shaft,
        _ when TankContents.IsTank(template) => RebuildKind.Storage,
        _ => RebuildKind.Unsupported,
    };

    internal static bool IsPoweredWorkshop(string template) => template is
        "Smelter.Folktails" or "Smelter.IronTeeth" or
        "LumberMill.Folktails" or "IndustrialLumberMill.IronTeeth" or
        "GearWorkshop.Folktails" or "GearWorkshop.IronTeeth" or
        "WoodWorkshop.Folktails" or "WoodWorkshop.IronTeeth" or
        "PaperMill.Folktails" or "PrintingPress.Folktails" or "GreaseFactory.IronTeeth";
}
