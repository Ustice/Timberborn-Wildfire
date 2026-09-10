using Bindito.Core;
using Timberborn.BlueprintSystem;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.FireBell;

public sealed record NaturalWaterSourceQaSpec : ComponentSpec;
public sealed record NaturalWaterIntakeSpec : ComponentSpec;

// Register production intakes and preserve the older QA template for copied saves.
[Context("Game")]
public sealed class NaturalWaterSourceQaConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<TimberbornWaterCreditBoundary>().AsSingleton();
        Bind<TimberbornNaturalWaterSource>().AsTransient();
        Bind<NaturalWaterSourceShore>().AsSingleton();
        Bind<NaturalWaterSourceFactory>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<NaturalWaterSourceQaSpec, TimberbornNaturalWaterSource>();
            builder.AddDecorator<NaturalWaterIntakeSpec, TimberbornNaturalWaterSource>();
            return builder.Build();
        }
    }
}
