using Bindito.Core;
using Timberborn.EntityPanelSystem;
using Timberborn.TemplateInstantiation;
using Timberborn.WorkSystem;
using Timberborn.InventorySystem;
using Timberborn.Emptying;

namespace Wildfire.Timberborn.FireBell;

[Context("Game")]
public sealed class FireBellConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<FireBellStation>().AsTransient();
        Bind<KeeperEntry>().AsTransient();
        Bind<FireBellReturnsInitializer>().AsSingleton();
        Bind<FireBellRange>().AsTransient();
        Bind<BellPresentation>().AsTransient();
        Bind<BrigadeWorkplacesTab>().AsSingleton();
        Bind<FireBellRoster>().AsSingleton();
        Bind<FireBellMobilization>().AsSingleton();
        Bind<FireBrigadeWorkplace>().AsTransient();
        Bind<BrigadeMarkers>().AsTransient();
        Bind<BrigadeDutyFragment>().AsSingleton();
        Bind<FireBellPreparationFragment>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<Panel>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        private readonly FireBellReturnsInitializer _returns;
        public Module(FireBellReturnsInitializer returns) => _returns = returns;

        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<WildfireFireBellSpec, FireBellStation>();
            builder.AddDedicatedDecorator<FireBellStation, Inventory>(_returns);
            builder.AddDecorator<FireBellStation, Emptiable>();
            builder.AddDecorator<FireBellStation, EmptyInventoriesWorkplaceBehavior>();
            builder.AddDecorator<FireBellStation, RemoveUnwantedStockWorkplaceBehavior>();
            builder.AddDecorator<FireBellStation, FireBellRange>();
            builder.AddDecorator<FireBellStation, BellPresentation>();
            builder.AddDecorator<FireBellStation, KeeperEntry>();
            builder.AddDecorator<FireBellStation, WaitInsideIdlyWorkplaceBehavior>();
            builder.AddDecorator<Workplace, FireBrigadeWorkplace>();
            return builder.Build();
        }
    }

    private sealed class Panel : IProvider<EntityPanelModule>
    {
        private readonly FireBellPreparationFragment _fragment;
        private readonly BrigadeDutyFragment _duty;

        public Panel(FireBellPreparationFragment fragment, BrigadeDutyFragment duty)
        {
            _fragment = fragment;
            _duty = duty;
        }

        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_fragment, 0);
            builder.AddBottomFragment(_duty);
            return builder.Build();
        }
    }
}
