using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Ash;

// Optional input for the Folktails shower experiment. Only the trial module
// installs it. The fire adapter must recognize this inventory even when empty.
public sealed class SoapDishInitializer : IDedicatedDecoratorInitializer<SoapDish, Inventory>
{
    private readonly InventoryInitializerFactory _factory;
    public SoapDishInitializer(InventoryInitializerFactory factory) => _factory = factory;

    public void Initialize(SoapDish dish, Inventory inventory)
    {
        var init = _factory.Create(inventory, 4, "Wildfire.SoapDish");
        init.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateAsGivable(SoapDish.Id), 4));
        init.HasPublicInput();
        init.Initialize();
        dish.Inventory = inventory;
    }
}

public sealed class SoapDish : BaseComponent, IFinishedStateListener
{
    public const string Id = "WildfireSoap";
    public Inventory Inventory { get; internal set; } = null!;

    public void OnEnterFinishedState() => Inventory.Enable();
    public void OnExitFinishedState() => Inventory.Disable();
}
