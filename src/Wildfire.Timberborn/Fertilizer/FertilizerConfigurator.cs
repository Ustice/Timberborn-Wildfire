using Bindito.Core;
using Timberborn.Beavers;
using Timberborn.EntityPanelSystem;
using Timberborn.InventorySystem;
using Timberborn.Planting;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Fertilizer;

[Context("Game")]
public sealed class FertilizerConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<FertilizerDesignationWorkplaceBehavior>().AsTransient();
        Bind<FertilizerBehavior>().AsTransient();
        Bind<FertilizerExecutor>().AsTransient();
        Bind<FertilizerSatchel>().AsTransient();
        Bind<FertilizerRecoveryRoot>().AsTransient();
        Bind<FertilizerRecoveryExecutor>().AsTransient();
        Bind<FertilizerSatchelInventoryInitializer>().AsSingleton();
        Bind<FertilizerFragment>().AsSingleton();
        Bind<FertilizerDesignationFragment>().AsSingleton();
        Bind<FertilizerWorkplaceFragment>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<PanelModule>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }
    private sealed class PanelModule : IProvider<EntityPanelModule>
    {
        private readonly FertilizerFragment _fragment;
        private readonly FertilizerDesignationFragment _orders;
        private readonly FertilizerWorkplaceFragment _workplace;
        public PanelModule(FertilizerFragment fragment, FertilizerDesignationFragment orders, FertilizerWorkplaceFragment workplace)
        { _fragment = fragment; _orders = orders; _workplace = workplace; }
        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_fragment, 0);
            builder.AddMiddleFragment(_orders, 0);
            builder.AddMiddleFragment(_workplace, 0);
            return builder.Build();
        }
    }
    private sealed class Module : IProvider<TemplateModule>
    {
        private readonly FertilizerSatchelInventoryInitializer _satchel;
        public Module(FertilizerSatchelInventoryInitializer satchel) => _satchel = satchel;
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<PlanterBuilding, FertilizerDesignationWorkplaceBehavior>();
            builder.AddDecorator<AdultSpec, FertilizerSatchel>();
            builder.AddDedicatedDecorator<FertilizerSatchel, Inventory>(_satchel);
            builder.AddDecorator<AdultSpec, FertilizerBehavior>();
            builder.AddDecorator<AdultSpec, FertilizerExecutor>();
            builder.AddDecorator<AdultSpec, FertilizerRecoveryRoot>();
            builder.AddDecorator<AdultSpec, FertilizerRecoveryExecutor>();
            return builder.Build();
        }
    }
}
