using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.TemplateInstantiation;
using Timberborn.Workshops;

namespace Wildfire.Timberborn.Ignition;

[Context("Game")]
public sealed class NaturalIgnitionConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<NaturalIgnitionRegistry>().AsSingleton();
        Bind<WorkshopExhaust>().AsTransient();
        Bind<NaturalIgnitionSource>().AsTransient();
        Bind<TimberbornNaturalIgnition>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<ManufactorySpec, WorkshopExhaust>();
            builder.AddDecorator<BlockObject, NaturalIgnitionSource>();
            return builder.Build();
        }
    }
}
