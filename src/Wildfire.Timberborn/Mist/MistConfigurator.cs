using Bindito.Core;
using Timberborn.Emptying;
using Timberborn.EntityPanelSystem;
using Timberborn.InventorySystem;
using Timberborn.TemplateInstantiation;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.Mist;

[Context("Game")]
public sealed class MistConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<MistTower>().AsTransient();
        Bind<MistPresentation>().AsTransient();
        Bind<MistRange>().AsTransient();
        Bind<MistTankInitializer>().AsSingleton();
        Bind<MistFragment>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<Panel>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        private readonly MistTankInitializer _supply;
        public Module(MistTankInitializer supply) => _supply = supply;

        public TemplateModule Get()
        {
            var builder = new TemplateModule.Builder();
            builder.AddDecorator<WildfireMistTowerSpec, MistTower>();
            builder.AddDecorator<MistTower, MistRange>();
            builder.AddDecorator<MistTower, MistPresentation>();
            builder.AddDedicatedDecorator<MistTower, Inventory>(_supply);
            builder.AddDecorator<MistTower, Emptiable>();
            builder.AddDecorator<MistTower, EmptyInventoriesWorkplaceBehavior>();
            builder.AddDecorator<MistTower, RemoveUnwantedStockWorkplaceBehavior>();
            builder.AddDecorator<MistTower, WaitInsideIdlyWorkplaceBehavior>();
            return builder.Build();
        }
    }

    private sealed class Panel : IProvider<EntityPanelModule>
    {
        private readonly MistFragment _fragment;
        public Panel(MistFragment fragment) => _fragment = fragment;
        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_fragment, 0);
            return builder.Build();
        }
    }
}
