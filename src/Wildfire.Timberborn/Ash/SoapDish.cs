using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Ash;

// Optional public input. Water use and native attraction admission stay independent of soap.
public sealed class SoapDishInitializer : IDedicatedDecoratorInitializer<SoapDish, Inventory>
{
    private readonly InventoryInitializerFactory _factory;
    public SoapDishInitializer(InventoryInitializerFactory factory) => _factory = factory;

    public void Initialize(SoapDish dish, Inventory inventory)
    {
        var init = _factory.Create(inventory, SoapDish.Capacity, "Wildfire.SoapDish");
        init.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateAsGivable(SoapDish.Id), SoapDish.Capacity));
        init.HasPublicInput();
        init.Initialize();
        dish.Inventory = inventory;
    }
}

public sealed class SoapDish : BaseComponent, IFinishedStateListener
{
    public const string Id = "WildfireSoap";
    public const int Capacity = 4;
    public Inventory Inventory { get; internal set; } = null!;

    public void OnEnterFinishedState() => Inventory.Enable();
    public void OnExitFinishedState() => Inventory.Disable();
}
