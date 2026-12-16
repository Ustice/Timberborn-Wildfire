using Bindito.Core;
using Timberborn.Automation;
using Timberborn.EntityPanelSystem;
using Timberborn.TemplateInstantiation;

namespace Wildfire.Timberborn.Automation;

[Context("Game")]
public sealed class SensorConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<AirQualitySensor>().AsTransient();
        Bind<HeatSensor>().AsTransient();
        Bind<SensorRange>().AsTransient();
        Bind<SensorFragment>().AsSingleton();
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
            builder.AddDecorator<HeatSensor, SensorRange>();
            builder.AddDecorator<WildfireAirQualitySensorSpec, AirQualitySensor>();
            builder.AddDecorator<AirQualitySensor, AutomatorIlluminator>();
            builder.AddDecorator<AirQualitySensor, SensorRange>();
            return builder.Build();
        }
    }

    private sealed class Panel : IProvider<EntityPanelModule>
    {
        private readonly SensorFragment _fragment;

        public Panel(SensorFragment fragment)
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
