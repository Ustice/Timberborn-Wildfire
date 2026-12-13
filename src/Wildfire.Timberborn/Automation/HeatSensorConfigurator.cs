using Bindito.Core;
using Timberborn.Automation;
using Timberborn.EntityPanelSystem;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Automation;

[Context("Game")]
public sealed class HeatSensorConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<HeatSensor>().AsTransient();
        Bind<HeatSensorFragment>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<Panel>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<WildfireHeatSensorSpec, HeatSensor>();
            builder.AddDecorator<HeatSensor, AutomatorIlluminator>();
            return builder.Build();
        }
    }

    private sealed class Panel : IProvider<EntityPanelModule>
    {
        private readonly HeatSensorFragment _fragment;

        public Panel(HeatSensorFragment fragment)
        {
            _fragment = fragment;
        }

        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_fragment, 0);
            return builder.Build();
        }
    }
}
