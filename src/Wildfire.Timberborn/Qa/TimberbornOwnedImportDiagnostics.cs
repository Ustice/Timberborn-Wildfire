#if WILDFIRE_DEVELOPMENT_QA
using Bindito.Core;
using Timberborn.EntitySystem;
using Timberborn.ConstructionSites;
using Timberborn.TerrainPhysics;
using Timberborn.MapIndexSystem;
using Timberborn.MapStateSystem;
using Timberborn.SingletonSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.SoilMoistureSystem;
using Timberborn.TerrainSystem;
using Timberborn.TickSystem;
using Timberborn.WaterSystem;
using Timberborn.WorldPersistence;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Qa;

// Automatic read-only probe plus explicit development sessions for copied-world verification.
// These sessions never replace production dispatch. Release-policy builds omit this service.
public sealed partial class TimberbornOwnedImportDiagnostics : IUpdatableSingleton, IUnloadableSingleton, ILoadableSingleton, ISaveableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly MapSize _map;
    private readonly ITickableSingletonService _ticks;
    private readonly TimberbornInitialWorldProjectionProvider _capture;
    private readonly TimberbornOwnedStorageInventoryApi _inventory;
    private readonly ITimberbornFireLogSink _log;
    private readonly Action<TimberbornWorldDomain> _verifySession;
    private readonly Func<TimberbornOwnedQaSession> _startSession;
    private TimberbornOwnedQaSession? _qaSession;
    internal static readonly string[] SessionCommands = { "qa-owned-start", "qa-owned-step", "qa-owned-status", "qa-owned-verify", "qa-owned-stop", "qa-owned-cell", "qa-owned-ignite", "qa-owned-dry", "qa-owned-checkpoint", "qa-owned-resume", "qa-owned-rebuild" };
    private bool _attempted;

    public TimberbornOwnedImportDiagnostics(TimberbornFireRuntime runtime, MapSize map,
        EntityRegistry entities, EntityService entityService, TerrainMap voxels, ITerrainService terrain, MapIndexService indices,
        IThreadSafeColumnTerrainMap columns, ISoilMoistureService moisture,
        ISoilContaminationService contamination, IThreadSafeWaterMap water,
        ITickableSingletonService ticks, NativeResourceCoordinator guard, ISingletonLoader singletonLoader,
        ConstructionFactory construction, ITerrainPhysicsService physics)
    {
        _singletonLoader = singletonLoader;
        _runtime = runtime; _map = map; _ticks = ticks; _log = new UnityTimberbornFireLogSink();
        _capture = new(entities, TimberbornInitialEnvironmentCaptureProvider.ForOwnedWorld(
            map, voxels, terrain, indices, columns, moisture, contamination, water, ticks), guard);
        _inventory = new(entities);
        _verifySession = domain => TimberbornOwnedSessionDiagnostics.Verify(domain.WorldGrid, _capture, guard, entities, entityService, _log);
        _startSession = () => new(TimberbornNativeWorldDomain.Read(_map).WorldGrid, _capture, guard, entities, entityService, _log, construction, physics);
        _restoreSession = snapshot => new(TimberbornNativeWorldDomain.Read(_map).WorldGrid, _capture, guard, entities, entityService, _log, construction, physics, snapshot);
    }

    internal TimberbornQaCommandResult ExecuteSession(string commandText)
    {
        // Pausing leaves the last scheduled parallel tick outstanding. Native save uses this
        // same public barrier; QA resume must not require another save to obtain a settled read.
        if (_runtime.InitializationState == TimberbornRuntimeInitializationState.Ready &&
            !_ticks.IsStartingParallelTick && !_ticks.ParalleTicklIsFinished)
            _ticks.ForceFinishParallelTick();
        if (_runtime.InitializationState != TimberbornRuntimeInitializationState.Ready ||
            _ticks.IsStartingParallelTick || !_ticks.ParalleTicklIsFinished)
            throw new InvalidOperationException($"Native world is not settled for owned session QA: state={_runtime.InitializationState} " +
                $"starting={_ticks.IsStartingParallelTick} finished={_ticks.ParalleTicklIsFinished}.");
        var arguments = commandText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        string command = arguments[0];
        bool cellCommand = command is "qa-owned-cell" or "qa-owned-ignite" or "qa-owned-dry" or "qa-owned-rebuild";
        int cell = -1;
        if (cellCommand ? arguments.Length != 2 || !int.TryParse(arguments[1], out cell) : arguments.Length != 1)
            throw new ArgumentException("Owned command requires its exact arguments; cell commands take one integer index.");
        string detail;
        if (command == "qa-owned-start")
        {
            if (_pendingCheckpoint is not null) throw new InvalidOperationException("Resume or explicitly stop the saved owned checkpoint before starting a new session.");
            if (_qaSession is not null) throw new InvalidOperationException("Stop the existing owned QA session before starting another.");
            _qaSession = _startSession(); detail = _qaSession.Describe("started");
        }
        else if (command == "qa-owned-resume") detail = ResumeCheckpoint();
        else if (command == "qa-owned-checkpoint") detail = EnableCheckpoint();
        else if (command == "qa-owned-stop") { Unload(); detail = "owned_status=stopped"; }
        else
        {
            var session = _qaSession ?? throw new InvalidOperationException("Start an owned QA session first.");
            detail = command switch
            {
                "qa-owned-step" => session.Step(),
                "qa-owned-status" => session.Describe(),
                "qa-owned-verify" => session.VerifyRestore(),
                "qa-owned-cell" => session.ReadCell(cell),
                "qa-owned-ignite" => session.Ignite(cell),
                "qa-owned-dry" => session.Dry(cell),
                "qa-owned-rebuild" => session.Rebuild(cell),
                _ => throw new ArgumentException("Unknown owned session QA command."),
            };
        }
        _log.Info($"wildfire_owned_qa command={command} {detail}");
        return TimberbornQaCommandResult.CreateSuccess(command, TimberbornQaCommandState.Placeholder, SessionCommands, detail);
    }

    public void Unload() { _qaSession?.Dispose(); _qaSession = null; _pendingCheckpoint = null; _persistSession = false; }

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
            int constructionRows = 0, passiveBodies = 0;
            foreach (var body in captured.Bodies)
            {
                try
                {
                    _ = TimberbornMaterialProjectionCompiler.Compile(body);
                    if (body.Family == NativeBurnTargetFamily.Passive) passiveBodies++;
                    if (body.Shape is not (TimberbornInitialBodyShape.Structure or TimberbornInitialBodyShape.Stockpile)) continue;
                    var owner = new TimberbornOwnedStorageRegistration(body.EntityId, body.Family!.Value,
                        body.Inventories.Select(inventory => inventory.Declaration).ToArray());
                    var inventory = _inventory.Read(owner);
                    if (inventory.Status != TimberbornOwnedInventoryStatus.Available)
                        throw new NotSupportedException("Constructed owner has no complete original inventory readback.");
                    foreach (var row in inventory.Inventories.Where(row => row.Declaration.IsConstructionStock))
                    {
                        if (row.Status != TimberbornOwnedInventoryStatus.Excluded || row.Stacks.Count != 0)
                            throw new InvalidOperationException("Construction stock escaped into ordinary inventory readback.");
                        constructionRows++;
                    }
                }
                catch (NotSupportedException error) { failures.Add((body.SpecId, error.Message)); }
            }
            _log.Info($"wildfire_owned_import_diagnostics status=captured cells={domain.WorldGrid.CellCount} " +
                $"bodies={captured.Bodies.Count} excluded={captured.Excluded.Count} material_failures={failures.Count} " +
                $"passive_bodies={passiveBodies} construction_rows_excluded={constructionRows}");
            foreach (var group in failures.GroupBy(item => item.Reason))
                _log.Info($"wildfire_owned_import_gap count={group.Count()} " +
                    $"reason={TimberbornQaCommandBridge.FormatToken(group.Key)} " +
                    $"specs={TimberbornQaCommandBridge.FormatToken(string.Join("|", group.Select(item => item.Spec).Distinct().OrderBy(name => name)))}");
            if (failures.Count == 0) _verifySession(domain);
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
