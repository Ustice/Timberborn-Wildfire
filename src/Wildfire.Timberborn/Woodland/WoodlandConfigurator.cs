using Bindito.Core;
using Timberborn.BuildingsNavigation;
using Timberborn.Forestry;
using Timberborn.Gathering;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Planting;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Woodland;

[Context("Game")]
public sealed class WoodlandConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<WoodlandCare>().AsSingleton();
        Bind<WoodlandPlant>().AsTransient();
        Bind<WoodlandPost>().AsTransient();
        MultiBind<TemplateModule>().ToProvider<Templates>().AsSingleton();
    }

    private sealed class Templates : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            var builder = new TemplateModule.Builder();
            builder.AddDecorator<TreeComponentSpec, WoodlandPlant>();
            builder.AddDecorator<BushSpec, WoodlandPlant>();
            builder.AddDecorator<BuildingTerrainRange, WoodlandPost>();
            return builder.Build();
        }
    }
}
