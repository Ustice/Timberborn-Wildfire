#if WILDFIRE_DEVELOPMENT_QA
using Bindito.Core;
using Timberborn.EntitySystem;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SingletonSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Qa;

// One read-only development probe per loaded world. No simulator, bindings, inventory or
// consequence history is published. Release-policy builds omit this probe entirely.
public sealed class TimberbornOwnedImportDiagnostics : IUpdatableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly MapSize _map;
    private readonly ITickableSingletonService _ticks;
    private readonly TimberbornInitialWorldProjectionProvider _capture;
    private readonly ITimberbornFireLogSink _log;
    private bool _attempted;

    public TimberbornOwnedImportDiagnostics(TimberbornFireRuntime runtime, MapSize map,
        EntityRegistry entities, ITerrainService terrain, MapIndexService indices,
        IThreadSafeColumnTerrainMap columns, ISoilMoistureService moisture,
        ISoilContaminationService contamination, IThreadSafeWaterMap water,
        ITickableSingletonService ticks, NativeResourceCoordinator guard)
    {
        _runtime = runtime; _map = map; _ticks = ticks; _log = new UnityTimberbornFireLogSink();
        _capture = new(entities, TimberbornInitialEnvironmentCaptureProvider.ForOwnedWorld(
            map, terrain, indices, columns, moisture, contamination, water, ticks), guard);
    }

    public void UpdateSingleton()
    {
        if (_attempted || _runtime.InitializationState != TimberbornRuntimeInitializationState.Ready ||
            _ticks.IsStartingParallelTick || !_ticks.ParalleTicklIsFinished) return;
        _attempted = true;
        try
        {
            var domain = TimberbornNativeWorldDomain.Read(_map);
            var captured = _capture.Capture(domain.WorldGrid);
            var failures = new List<(string Spec, string Reason)>();
            foreach (var body in captured.Bodies)
            {
                try { _ = TimberbornMaterialProjectionCompiler.Compile(body); }
                catch (NotSupportedException error) { failures.Add((body.SpecId, error.Message)); }
            }
            _log.Info($"wildfire_owned_import_diagnostics status=captured cells={domain.WorldGrid.CellCount} " +
                $"bodies={captured.Bodies.Count} excluded={captured.Excluded.Count} material_failures={failures.Count}");
            foreach (var group in failures.GroupBy(item => item.Reason))
                _log.Info($"wildfire_owned_import_gap count={group.Count()} " +
                    $"reason={TimberbornQaCommandBridge.FormatToken(group.Key)} " +
                    $"specs={TimberbornQaCommandBridge.FormatToken(string.Join("|", group.Select(item => item.Spec).Distinct().OrderBy(name => name)))}");
        }
        catch (Exception error)
        {
            _log.Warning("wildfire_owned_import_diagnostics status=failed " +
                $"reason={TimberbornQaCommandBridge.FormatToken(error.ToString())}");
        }
    }
}

[Context("Game")]
public sealed class TimberbornOwnedImportDiagnosticsConfigurator : Configurator
{
    protected override void Configure() => Bind<TimberbornOwnedImportDiagnostics>().AsSingleton();
}
#endif
