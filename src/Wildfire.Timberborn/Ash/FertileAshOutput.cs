using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Ash;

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
        initializer.HasPublicOutput();
        initializer.Initialize();
        output.InitializeInventory(inventory);
    }
}
