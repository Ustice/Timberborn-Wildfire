using Bindito.Core;
using Timberborn.BlueprintSystem;
using Timberborn.Emptying;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;
using Timberborn.Workshops;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Timberborn.Soap;

public sealed record WildfireSoapDishSpec : ComponentSpec;

public sealed class SoapDishModule : IProvider<TemplateModule>
{
    private readonly SoapDishInitializer _initializer;
    public SoapDishModule(SoapDishInitializer initializer) => _initializer = initializer;

    public TemplateModule Get()
    {
        TemplateModule.Builder b = new();
        b.AddDecorator<WildfireSoapDishSpec, SoapDish>();
        b.AddDedicatedDecorator<SoapDish, Inventory>(_initializer);
        b.AddDecorator<SoapDish, Emptiable>();
        // Public input accepts fresh soap from the Herbalist. Haulers also need
        // a job at the Shower to fetch bars already stored in a warehouse.
        b.AddDecorator<SoapDish, FillInputWorkplaceBehavior>();
        b.AddDecorator<SoapDish, FillInputHaulBehaviorProvider>();
        b.AddDecorator<SoapDish, ShowerVisit>();
        return b.Build();
    }
}
