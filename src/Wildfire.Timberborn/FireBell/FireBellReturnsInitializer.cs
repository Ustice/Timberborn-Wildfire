using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.FireBell;

// One space per volunteer. Only an actual return can fill it. Native consumers
// can use the water, but haulers must never top the bell up from drinking stock.
public sealed class FireBellReturnsInitializer : IDedicatedDecoratorInitializer<FireBellStation, Inventory>
{
    private readonly InventoryInitializerFactory _factory;
    public FireBellReturnsInitializer(InventoryInitializerFactory factory) => _factory = factory;

    public void Initialize(FireBellStation bell, Inventory inventory)
    {
        const int limit = FireBellStation.BrigadeLimit;
        var init = _factory.Create(inventory, limit, "Wildfire.BucketReturns");
        init.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateGiveableAndTakeable(WardenEquipment.WaterId), limit));
        init.HasPublicOutput();
        init.Initialize();
        bell.Returns = inventory;
    }
}
