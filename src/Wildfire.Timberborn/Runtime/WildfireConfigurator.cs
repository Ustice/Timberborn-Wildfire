using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Soap;
using Wildfire.Timberborn.Beavers.Emergency;
using Wildfire.Timberborn.Resources;
using Bindito.Core;
using Timberborn.EntityPanelSystem;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.FireResponse.Presentation;
using Timberborn.WorkSystem;
using Timberborn.Beavers;
using Timberborn.InventorySystem;
using Timberborn.Emptying;
using Timberborn.Gathering;
using Timberborn.TemplateInstantiation;
using Wildfire.Timberborn.Qa;

namespace Wildfire.Timberborn.Runtime;

[Context("Game")]
public sealed class WildfireConfigurator : Configurator
{
    protected override void Configure()
    {
        Bind<IWildfireReleaseSettingsStore>()
            .To<TimberbornSettingsSystemWildfireReleaseSettingsStore>()
            .AsSingleton();
        Bind<WildfireReleaseSettings>().AsSingleton();
        Bind<WildfireReleaseSettingsInitializer>().AsSingleton();
        Bind<WildfirePlayerSettings>().AsSingleton();
        Bind<WildfireSettingsPanel>().AsSingleton();
        Bind<TimberbornFireSimParameterPresetState>().AsSingleton();
        Bind<ITimberbornWindProvider>().To<TimberbornWindProvider>().AsSingleton();
        Bind<ITimberbornGpuVisualFieldSurface>().To<TimberbornLiveGpuVisualFieldSurface>().AsSingleton();
        Bind<ITimberbornFireSimulatorFactory>().To<TimberbornComputeFireSimulatorFactory>().AsSingleton();
        Bind<WildfireCamera>().AsSingleton();
        Bind<TimberbornPlayerFireAlertCameraFocus>().AsSingleton();
        Bind<ITimberbornFireLogSink>().To<UnityTimberbornFireLogSink>().AsSingleton();
        Bind<ITimberbornBeaverPositionProvider>().To<TimberbornEntityRegistryBeaverPositionProvider>().AsSingleton();
        Bind<ResidentExposure>().AsSingleton();
        Bind<TimberbornFireRuntime>().AsSingleton();
        Bind<Audio.FireAudio>().AsSingleton();
        Bind<TimberbornFireRuntimeInitializer>().AsSingleton();
        Bind<TimberbornOwnedRuntimeDependencies>().AsSingleton();
        Bind<TimberbornOwnedStructureRebuildApi>().AsSingleton();
        Bind<FireConditionFragment>().AsSingleton();
        Bind<StructureRecoveryFragment>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<StructureRecoveryPanelModuleProvider>().AsSingleton();
        Bind<StructureAtlas>().AsSingleton();
        Bind<FireResponseCoverage>().AsSingleton();
        Bind<ResponseOutline>().AsSingleton();
        Bind<PlannedBurnService>().AsSingleton();
        Bind<ExplosionObserver>().AsSingleton();
#if WILDFIRE_MEMBERSHIP_PROBE
        Bind<TimberbornMembershipListener>().AsSingleton();
#endif
        Bind<TimberbornBurnSelectedEntityTool>().AsSingleton();
        Bind<TimberbornDemolitionBurnToolButton>().AsSingleton();
        Bind<TimberbornFertilizeDesignationService>().AsSingleton();
        Bind<FertilizerArea>().AsSingleton();
        Bind<Fertilizer.FertilizerCleanup>().AsSingleton();
        Bind<TimberbornFertilizeTool>().AsSingleton();
        Bind<TimberbornFertilizeFieldsToolButton>().AsSingleton();
        Bind<TimberbornFertilizeForestryToolButton>().AsSingleton();
        Bind<TimberbornDeferredToolButtonInstaller>().AsSingleton();
        Bind<TimberbornFertileAshFieldWorkplaceBehavior>().AsTransient();
        Bind<GathererEntry>().AsTransient();
        Bind<ShowerVisit>().AsTransient();
        Bind<SoapDish>().AsTransient();
        Bind<SoapDishInitializer>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<SoapDishModule>().AsSingleton();
        Bind<ShowerService>().AsSingleton();
        Bind<SoapDishFragment>().AsSingleton();
        Bind<AshHarvestRecovery>().AsSingleton();
        Bind<AshHarvestExecutor>().AsTransient();
        Bind<FertileAshOutput>().AsTransient();
        Bind<FertileAshOutputInitializer>().AsSingleton();
        Bind<AshHarvestBehavior>().AsTransient();
        Bind<ResourceMarker>().AsTransient();
        Bind<AshDepositPanel>().AsSingleton();
        Bind<AshDepositInspector>().AsSingleton();
        Bind<LooseAshFragment>().AsSingleton();
        Bind<AshHarvestFragment>().AsSingleton();
        Bind<NativeFireClock>().AsSingleton();
        Bind<TimberbornNativeAshWashout>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<FertileAshFieldGatheringTemplateModuleProvider>().AsSingleton();
        Bind<TimberbornQaSession>().AsSingleton();
        Bind<TimberbornQaRuntimeCommands>().AsSingleton();
        Bind<ITimberbornQaSoilMoistureMapProbe>().To<TimberbornQaSoilMoistureMapProbe>().AsSingleton();
        Bind<ITimberbornQaCommandLogSink>().To<UnityTimberbornQaCommandLogSink>().AsSingleton();
        Bind<TimberbornQaCommandHost>().AsSingleton();
        Bind<TimberbornQaCommandFileBridge>().AsSingleton();
        Bind<WardenStationFragment>().AsSingleton();
        Bind<NativeResourceRecoveryNotification>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<SupplyPanelModuleProvider>().AsSingleton();
        Bind<CarryEmergencyFragment>().AsSingleton();
        MultiBind<EntityPanelModule>().ToProvider<CarryEmergencyPanelModuleProvider>().AsSingleton();
        Bind<CarryEmergencySession>().AsSingleton();
        Bind<WildfireCarryEmergencyExecutor>().AsTransient();
        Bind<CarryEmergencyInterrupter>().AsTransient();
        Bind<IdleWander>().AsTransient();
        Bind<IdleFireSafety>().AsTransient();
        Bind<NativeResourceCoordinator>().AsSingleton();
        Bind<FireSafetyField>().AsSingleton();
        Bind<SupplyRoutes>().AsSingleton();
        Bind<HeatViewShortcut>().AsSingleton();
        Bind<FireRiskView>().AsSingleton();
        Bind<HeatView>().AsSingleton();
        Bind<WardenTargetSelector>().AsSingleton();
        Bind<WardenStation>().AsTransient();
        Bind<WardenStationRange>().AsTransient();
        Bind<WardenGauge>().AsTransient();
        Bind<WardenEquipment>().AsTransient();
        Bind<WardenExecutor>().AsTransient();
        Bind<WardenBehavior>().AsTransient();
        Bind<WardenGearPresentation>().AsTransient();
        Bind<WardenStationInventoryInitializer>().AsSingleton();
        Bind<WardenEquipmentInventoryInitializer>().AsSingleton();
        MultiBind<TemplateModule>().ToProvider<WardenTemplateModuleProvider>().AsSingleton();
    }

    private sealed class StructureRecoveryPanelModuleProvider : IProvider<EntityPanelModule>
    {
        private readonly StructureRecoveryFragment _fragment;
        private readonly FireConditionFragment _condition;
        public StructureRecoveryPanelModuleProvider(StructureRecoveryFragment fragment, FireConditionFragment condition)
        { _fragment = fragment; _condition = condition; }
        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_condition, 0);
            builder.AddMiddleFragment(_fragment, 0);
            return builder.Build();
        }
    }

    private sealed class CarryEmergencyPanelModuleProvider : IProvider<EntityPanelModule>
    {
        private readonly CarryEmergencyFragment _fragment;
        public CarryEmergencyPanelModuleProvider(CarryEmergencyFragment fragment) => _fragment = fragment;
        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_fragment, 1);
            return builder.Build();
        }
    }

    private sealed class SupplyPanelModuleProvider : IProvider<EntityPanelModule>
    {
        private readonly WardenStationFragment _fragment;
        private readonly AshHarvestFragment _ash;
        private readonly LooseAshFragment _looseAsh;
        private readonly SoapDishFragment _soap;
        public SupplyPanelModuleProvider(WardenStationFragment fragment, AshHarvestFragment ash, LooseAshFragment looseAsh, SoapDishFragment soap) =>
            (_fragment, _ash, _looseAsh, _soap) = (fragment, ash, looseAsh, soap);
        public EntityPanelModule Get()
        {
            EntityPanelModule.Builder builder = new();
            builder.AddMiddleFragment(_fragment, 0);
            builder.AddMiddleFragment(_ash, 0);
            builder.AddMiddleFragment(_looseAsh, 0);
            builder.AddMiddleFragment(_soap, 0);
            return builder.Build();
        }
    }

    private sealed class WardenTemplateModuleProvider : IProvider<TemplateModule>
    {
        private readonly WardenStationInventoryInitializer _station;
        private readonly WardenEquipmentInventoryInitializer _equipment;
        public WardenTemplateModuleProvider(WardenStationInventoryInitializer station, WardenEquipmentInventoryInitializer equipment)
        { _station = station; _equipment = equipment; }
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<WildfireWardenStationSpec, WardenStation>();
            builder.AddDecorator<WardenStation, WardenStationRange>();
            builder.AddDecorator<WardenStation, WardenGauge>();
            builder.AddDedicatedDecorator<WardenStation, Inventory>(_station);
            // Native public-input selection requires Emptiable's IInventoryValidator.
            builder.AddDecorator<WardenStation, Emptiable>();
            builder.AddDecorator<WardenStation, EmptyInventoriesWorkplaceBehavior>();
            builder.AddDecorator<WardenStation, RemoveUnwantedStockWorkplaceBehavior>();
            // After response, hauling and stock work, keep the idle watch near
            // the refill point. Timberborn owns the walk, wait and shift change.
            builder.AddDecorator<WardenStation, WaitInsideIdlyWorkplaceBehavior>();
            builder.AddDecorator<AdultSpec, WardenEquipment>();
            builder.AddDedicatedDecorator<WardenEquipment, Inventory>(_equipment);
            builder.AddDecorator<AdultSpec, WardenExecutor>();
            builder.AddDecorator<AdultSpec, WardenBehavior>();
            builder.AddDecorator<AdultSpec, WardenGearPresentation>();
            builder.AddDecorator<AdultSpec, WildfireCarryEmergencyExecutor>();
            builder.AddDecorator<AdultSpec, CarryEmergencyInterrupter>();
            builder.AddDecorator<BeaverSpec, IdleWander>();
            builder.AddDecorator<BeaverSpec, IdleFireSafety>();
            return builder.Build();
        }
    }

    private sealed class FertileAshFieldGatheringTemplateModuleProvider : IProvider<TemplateModule>
    {
        private readonly FertileAshOutputInitializer _output;
        public FertileAshFieldGatheringTemplateModuleProvider(FertileAshOutputInitializer output) => _output = output;
        public TemplateModule Get()
        {
            TemplateModule.Builder builder = new();
            builder.AddDecorator<GathererFlag, FertileAshOutput>();
            builder.AddDedicatedDecorator<FertileAshOutput, Inventory>(_output);
            builder.AddDecorator<GathererFlag, TimberbornFertileAshFieldWorkplaceBehavior>();
            builder.AddDecorator<GathererFlag, GathererEntry>();
            builder.AddDecorator<AdultSpec, AshHarvestExecutor>();
            builder.AddDecorator<AdultSpec, AshHarvestBehavior>();
            return builder.Build();
        }
    }
}
