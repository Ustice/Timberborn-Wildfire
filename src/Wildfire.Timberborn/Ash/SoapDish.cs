using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.Goods;
using Timberborn.Localization;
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

public sealed class SoapDish : BaseComponent, IFinishedStateListener, IEntityDescriber
{
    public const string Id = "WildfireSoap";
    public const int Capacity = 4;
    public Inventory Inventory { get; internal set; } = null!;

    // The native hauler reserves room before pickup and releases it on
    // cancellation or delivery. Only stock in the dish can pay for a wash.
    internal int IncomingBars => Inventory.ReservedCapacity(Id);

    private readonly ILoc _loc;
    public SoapDish(ILoc loc) => _loc = loc;

    public IEnumerable<EntityDescription> DescribeEntity()
    {
        // Previews have no stock. Keep the conditional benefit separate from Wet fur.
        yield return EntityDescription.CreateTextSection(SpecialStrings.RowStarter +
            _loc.T("Wildfire.Soap.Description"), 1011);
    }

    public void OnEnterFinishedState() => Inventory.Enable();
    public void OnExitFinishedState() => Inventory.Disable();
}
