using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.MapIndexSystem;
using Timberborn.TerrainSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Ash;

[Context("Game")]
public sealed class TimberbornAshGrowthConfigurator : Configurator
{
    protected override void Configure() =>
        Bind<TimberbornAshGrowthTick>().ToProvider<GrowthProvider>().AsSingleton();

    private sealed class GrowthProvider : IProvider<TimberbornAshGrowthTick>
    {
        private readonly IDayNightCycle _clock;
        private readonly NativeResourceCoordinator _resources;
        private readonly TimberbornGrowableAshGrowthAdapter _growth;
        private readonly TimberbornAshGrowthReadiness _readiness;

        public GrowthProvider(IDayNightCycle clock, NativeResourceCoordinator resources,
            IBlockService blocks, MapIndexService indices, IThreadSafeColumnTerrainMap columns,
            TimberbornFireRuntime runtime, ITickableSingletonService ticks)
        {
            _clock = clock;
            _resources = resources;
            _growth = new(blocks, indices, columns);
            _readiness = new(runtime, ticks);
        }

        public TimberbornAshGrowthTick Get() => new(_clock, _resources, _growth, _readiness.Read);
    }
}
