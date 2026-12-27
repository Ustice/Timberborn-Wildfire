using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Gathering;
using Timberborn.EntitySystem;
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
    internal static GatheringPriority Order(GatherablePrioritizer prioritizer) =>
        prioritizer.PrioritizedGatherable?.GetSpec<TemplateSpec>().TemplateName switch
        {
            null => GatheringPriority.Balanced,
            TimberbornFireRuntime.FertileAshFieldGatherableTemplateName => GatheringPriority.FertileAsh,
            ContaminatedTemplate => GatheringPriority.ContaminatedAsh,
            _ => GatheringPriority.PlantsFirst
        };

    internal static GoodAmount Unit(WildfireAshQuality quality) => quality switch
    {
        WildfireAshQuality.Fertile => new(TimberbornAshFieldService.FertileAshGoodId, 1),
        WildfireAshQuality.Tainted => new(Contaminated, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(quality))
    };
}

/// <summary>Finite output for simulated ash, whose availability has no native plant-yielder entity.</summary>
public sealed class FertileAshOutput : BaseComponent, IFinishedStateListener, IPostInitializableEntity
{
    public const int Capacity = 20;
    public const string InventoryName = "Wildfire.FertileAshOutput";
    public Inventory Inventory { get; private set; } = null!;
    internal AshCandidates Allowed { get; private set; }

    // Tapper's Shacks also have GathererFlag. Its native list is ready after
    // initialization. Retain the inventory for existing loads and deliveries.
    public void PostInitializeEntity()
    {
        var flag = GetComponent<GathererFlag>();
        Allowed = new(WildfireAshQuality.None,
            flag.CanGather(TimberbornFireRuntime.FertileAshFieldGatherableTemplateName),
            flag.CanGather(AshHarvestGoods.ContaminatedTemplate));
    }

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
