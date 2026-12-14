using Bindito.Core;
using Timberborn.EntityPanelSystem;
using Timberborn.TemplateInstantiation;
using Timberborn.WorkSystem;

namespace Wildfire.Timberborn.FireBell;

[Context("Game")]
public sealed class FireBellConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<FireBellStation>().AsTransient();
        Bind<FireBellRange>().AsTransient();
        Bind<BellPresentation>().AsTransient();
        Bind<FireBellRoster>().AsSingleton();
        Bind<FireBellMobilization>().AsSingleton();
        Bind<FireBrigadeWorkplace>().AsTransient();
        Bind<FireBellPreparationFragment>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<Module>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<Panel>().AsSingleton();
    }

    private sealed class Module : IProvider<TemplateModule>
    {
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<WildfireFireBellSpec, FireBellStation>();
            builder.AddDecorator<FireBellStation, FireBellRange>();
            builder.AddDecorator<FireBellStation, BellPresentation>();
            builder.AddDecorator<FireBellStation, WaitInsideIdlyWorkplaceBehavior>();
            builder.AddDecorator<Workplace, FireBrigadeWorkplace>();
            return builder.Build();
        }
    }

    private sealed class Panel : IProvider<EntityPanelModule>
    {
        private readonly FireBellPreparationFragment _fragment;
        public Panel(FireBellPreparationFragment fragment) => _fragment = fragment;
        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_fragment, 0);
            return builder.Build();
        }
    }
}
