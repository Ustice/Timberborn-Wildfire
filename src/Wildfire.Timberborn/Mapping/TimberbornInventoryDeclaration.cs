namespace Wildfire.Timberborn.Mapping;

// Declared native capability, independent of physical stock and admitted material/effect roles.
public enum TimberbornNativeInventoryRole { Stockpile, SimpleOutput, GoodStack, Manufactory, RecoveredGoodStack, WardenStation = 5, FertileAshOutput = 6, ConstructionSite = 7, BreedingPod = 8, SoapDish = 9, GoodConsumingBuilding = 10, BucketReturns = 11, MistWater = 12 }

public sealed record TimberbornInventoryDeclaration
{
    public TimberbornInventoryDeclaration(TimberbornNativeInventoryRole role, string componentName)
    {
        if (!Enum.IsDefined(typeof(TimberbornNativeInventoryRole), role)) throw new ArgumentOutOfRangeException(nameof(role));
        if (string.IsNullOrWhiteSpace(componentName)) throw new ArgumentException("Native inventory requires its exact component name.", nameof(componentName));
        Role = role; ComponentName = componentName;
    }
    public TimberbornNativeInventoryRole Role { get; }
    public string ComponentName { get; }
    internal bool IsBuildingInventory => Role is TimberbornNativeInventoryRole.Stockpile or
        TimberbornNativeInventoryRole.SimpleOutput or TimberbornNativeInventoryRole.FertileAshOutput or
        TimberbornNativeInventoryRole.Manufactory or TimberbornNativeInventoryRole.WardenStation or
        TimberbornNativeInventoryRole.MistWater or
        TimberbornNativeInventoryRole.ConstructionSite or TimberbornNativeInventoryRole.BreedingPod or
        TimberbornNativeInventoryRole.BucketReturns or TimberbornNativeInventoryRole.SoapDish or TimberbornNativeInventoryRole.GoodConsumingBuilding;

    // Native retains paid building costs here after completion. They belong to structural
    // accounting, not an additional stored-good material or ordinary stock withdrawal.
    public bool IsConstructionStock => Role == TimberbornNativeInventoryRole.ConstructionSite;
}
