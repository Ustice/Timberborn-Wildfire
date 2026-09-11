using Bindito.Core;
using Timberborn.Beavers;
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
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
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
