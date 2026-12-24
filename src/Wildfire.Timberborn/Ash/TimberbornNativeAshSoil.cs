using Bindito.Core;
using Timberborn.MapIndexSystem;
using Timberborn.Multithreading;
using Timberborn.SingletonSystem;
using Timberborn.SoilContaminationSystem;
using Timberborn.TerrainSystem;
using Timberborn.TickSystem;
using UnityEngine;

namespace Wildfire.Timberborn.Ash;

/// <summary>Transient ash source; native soil retains all persistent candidates, levels and publication.</summary>
public sealed class TimberbornNativeAshSoil : IPostLoadableSingleton, IUnloadableSingleton
{
    private readonly TimberbornFireRuntime _runtime;
    private readonly ISoilContaminationService _soil;
    private readonly ITickableSingletonService _ticks;
    private readonly MapIndexService _indices;
    private readonly IThreadSafeColumnTerrainMap _columns;
    private readonly SoilTick _tick;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private TimberbornNativeSoilContract? _contract;
    private TimberbornAshSoilSourceMap? _sources;
    internal int SourceSchedules { get; private set; }
    internal int LastSourceCount { get; private set; }

    public TimberbornNativeAshSoil(TimberbornFireRuntime runtime, ISoilContaminationService soil,
        ITickableSingletonService ticks, MapIndexService indices, IThreadSafeColumnTerrainMap columns)
    {
        _runtime = runtime; _soil = soil; _ticks = ticks; _indices = indices; _columns = columns;
        _tick = new(this);
    }

    public void PostLoad()
    {
        if (_contract is not null) throw new InvalidOperationException("Ash soil source cannot be installed twice.");
        TimberbornNativeSoilContract contract;
        TimberbornAshSoilSourceMap sources;
        try
        {
            contract = new(_soil, _ticks, _indices, _columns);
            sources = new(_indices, _columns, contract.Tasks.Maximum);
            contract.Replace(contract.Original, _tick);
        }
        catch (NotSupportedException exception)
        {
            Debug.LogWarning("Wildfire native ash soil source unavailable: " + exception.Message);
            return;
        }

        // A rebuilt scheduler can expose the original tick while the runtime
        // still owns a previous source. Never leave a rejected tick installed.
        try { _runtime.RegisterNativeAshSoil(this); }
        catch
        {
            contract.Replace(_tick, contract.Original);
            throw;
        }
        _contract = contract;
        _sources = sources;
    }

    public void Unload()
    {
        if (_contract is { } contract && contract.ContainsExactlyOnce(_tick)) contract.Replace(_tick, contract.Original);
        _runtime.UnregisterNativeAshSoil(this);
        _contract = null; _sources = null; SourceSchedules = 0; LastSourceCount = 0;
    }

    // Scheduling is not a claim that native level equalization or plant publication has already run.
    internal TimberbornTaintedAshSoilPoisoningSummary Summary => LastSourceCount == 0
        ? TimberbornTaintedAshSoilPoisoningSummary.Empty
        : new(LastSourceCount, 0, TimberbornTaintedAshSoilPoisoningOutcome.SourceScheduled);

    internal string Describe(Vector3Int coordinates)
    {
        int horizontal = _indices.CellToIndex(new Vector2Int(coordinates.x, coordinates.y));
        bool mapped = _columns.TryGetIndexAtCeiling(horizontal, coordinates.z, out int column);
        float level = mapped ? _soil.Contamination(column) : 0;
        var authority = mapped && _contract is not null ? _contract.Tasks.ReadAtRest(column) : default;
        return FormattableString.Invariant($"native_soil=read x={coordinates.x} y={coordinates.y} z={coordinates.z} mapped={mapped} column={column} contamination={level:R} candidate={authority.Candidate:R} saved_level={authority.Level:R} contaminated={_soil.SoilIsContaminated(coordinates)} source_installed={_contract is not null} source_schedules={SourceSchedules} source_columns={LastSourceCount}");
    }

    private TimberbornAshSoilSource[] CaptureSources(TimberbornNativeSoilTasks tasks)
    {
        if (_runtime.InitializedGrid is not { } grid) return Array.Empty<TimberbornAshSoilSource>();
        var deposits = _runtime.ReadTaintedAshSoilCandidates();
        return deposits.Count == 0 ? Array.Empty<TimberbornAshSoilSource>()
            : _sources!.Capture(grid, deposits, tasks.Barriers());
    }

    private void StartParallelTick()
    {
        if (Environment.CurrentManagedThreadId != _thread || !_ticks.IsStartingParallelTick ||
            _contract is null || !_contract.ContainsExactlyOnce(_tick))
            throw new InvalidOperationException("Ash soil source requires the original native scheduling boundary.");
        var tasks = _contract.Tasks;
        var sources = CaptureSources(tasks);
        LastSourceCount = sources.Length;
        if (sources.Length == 0) { _contract.Original.StartParallelTick(); return; }
        // Construct and validate everything before scheduling any worker. Each task captures this generation's arrays.
        var preparation = new Single(tasks.Preparation());
        var counting = new Loop(tasks.Counting());
        var publication = new Loop(tasks.Publication());
        var candidates = tasks.Candidates();
        var previous = tasks.PreviousCandidates();
        if (sources.Any(source => source.Column < 0 || source.Column >= candidates.Length || source.Column >= previous.Length))
            throw new InvalidOperationException("Ash soil column generation does not match native candidate storage.");
        var sourceStep = new TimberbornAshSoilSourceStep(candidates, previous, sources, tasks.SpreadingRate);
        tasks.Parallelizer.Schedule(in preparation).ContinueWith(0, tasks.Height, 1, in counting)
            .ContinueWith(in sourceStep).ContinueWith(0, tasks.Height, 5, in publication);
        SourceSchedules++;
    }

    // Only this private object replaces the original entry. Singleton discovery cannot schedule a duplicate.
    private sealed class SoilTick : IParallelTickableSingleton
    {
        private readonly TimberbornNativeAshSoil _owner;
        internal SoilTick(TimberbornNativeAshSoil owner) => _owner = owner;
        public void StartParallelTick() => _owner.StartParallelTick();
    }
    private readonly struct Single : IParallelizerSingleTask
    {
        private readonly IParallelizerSingleTask _native;
        internal Single(IParallelizerSingleTask native) => _native = native;
        public void Run() => _native.Run();
    }
    private readonly struct Loop : IParallelizerLoopTask
    {
        private readonly IParallelizerLoopTask _native;
        internal Loop(IParallelizerLoopTask native) => _native = native;
        public void Run(int row) => _native.Run(row);
    }
}

[Context("Game")]
public sealed class TimberbornNativeAshSoilConfigurator : Configurator
{
    protected override void Configure() => Bind<TimberbornNativeAshSoil>().AsSingleton();
}
