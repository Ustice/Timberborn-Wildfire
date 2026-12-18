using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Gathering;
using Timberborn.Goods;
using Timberborn.TemplateSystem;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Ash;

internal static class AshHarvestGoods
{
    internal const string Contaminated = "ContaminatedAsh";
    internal const string ContaminatedTemplate = "ContaminatedAshField";

    // A native plant priority still allows either grade of ash, after
    // ordinary gathering. Keep the panel and job order in agreement.
    internal static (WildfireAshQuality Grade, bool PlantsFirst) Order(GatherablePrioritizer prioritizer) =>
        prioritizer.PrioritizedGatherable?.GetSpec<TemplateSpec>().TemplateName switch
        {
            null => default,
            TimberbornFireRuntime.FertileAshFieldGatherableTemplateName => (WildfireAshQuality.Fertile, false),
            ContaminatedTemplate => (WildfireAshQuality.Tainted, false),
            _ => (WildfireAshQuality.None, true)
        };

    internal static GoodAmount Unit(WildfireAshQuality quality) => quality switch
    {
        WildfireAshQuality.Fertile => new(TimberbornAshFieldService.FertileAshGoodId, 1),
        WildfireAshQuality.Tainted => new(Contaminated, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(quality))
    };
}

/// <summary>Finite output for simulated ash, whose availability has no native plant-yielder entity.</summary>
public sealed class FertileAshOutput : BaseComponent, IFinishedStateListener
{
    public const int Capacity = 20;
    public const string InventoryName = "Wildfire.FertileAshOutput";
    public Inventory Inventory { get; private set; } = null!;
    public void InitializeInventory(Inventory inventory)
    {
        if (Inventory is not null) throw new InvalidOperationException("Fertile ash output is already initialized.");
        Inventory = inventory;
    }
    public void OnEnterFinishedState() => Inventory.Enable();
    public void OnExitFinishedState() => Inventory.Disable();
}

public sealed class FertileAshOutputInitializer : IDedicatedDecoratorInitializer<FertileAshOutput, Inventory>
{
    private readonly InventoryInitializerFactory _factory;
    public FertileAshOutputInitializer(InventoryInitializerFactory factory) => _factory = factory;
    public void Initialize(FertileAshOutput output, Inventory inventory)
    {
        var initializer = _factory.Create(inventory, FertileAshOutput.Capacity, FertileAshOutput.InventoryName);
        initializer.AddAllowedGood(new StorableGoodAmount(
            StorableGood.CreateAsTakeable(TimberbornAshFieldService.FertileAshGoodId), FertileAshOutput.Capacity));
        initializer.AddAllowedGood(new StorableGoodAmount(
            StorableGood.CreateAsTakeable(AshHarvestGoods.Contaminated), FertileAshOutput.Capacity));
        initializer.HasPublicOutput();
        initializer.Initialize();
        output.InitializeInventory(inventory);
    }
}
