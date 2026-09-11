using Bindito.Core;
using Timberborn.ConstructionSites;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.FireSafety;

[Context("Game")]
public sealed class ConstructionFireSafetyConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<ConstructionFireSafety>().AsSingleton();
        Bind<FireConstructionSite>().AsTransient();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<ConstructionSite, FireConstructionSite>();
            return builder.Build();
        }
    }
}
