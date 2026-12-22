using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Timberborn.Beavers;

public sealed class TimberbornBeaverFieldExposureTelemetry
{
    public const float RespiratorySmokeThreshold = 0.18f;
    public const float BurnFireThreshold = 0.12f;
    public const float ToxicSmokeThreshold = 0.55f;
    public const float TaintedAftermathAshThreshold = 0.35f;

    private readonly ITimberbornBeaverPositionProvider _positionProvider;
    private readonly ITimberbornGpuVisualFieldSurface _visualFieldSurface;
    private readonly ITimberbornFireLogSink _logSink;
    private readonly bool _logPerBeaverSamples;
    private SampleWorkspace? _spare;

    private TimberbornBeaverFieldExposureSnapshot _lastSnapshot =
        TimberbornBeaverFieldExposureSnapshot.Unavailable("not_sampled");

    public TimberbornBeaverFieldExposureTelemetry(
        ITimberbornBeaverPositionProvider positionProvider,
        ITimberbornGpuVisualFieldSurface visualFieldSurface,
        ITimberbornFireLogSink logSink,
        bool logPerBeaverSamples = false)
    {
        _positionProvider = positionProvider ?? throw new ArgumentNullException(nameof(positionProvider));
        _visualFieldSurface = visualFieldSurface ?? throw new ArgumentNullException(nameof(visualFieldSurface));
        _logSink = logSink ?? throw new ArgumentNullException(nameof(logSink));
        _logPerBeaverSamples = logPerBeaverSamples;
    }

    public TimberbornBeaverFieldExposureSnapshot LastSnapshot => _lastSnapshot;

    public TimberbornBeaverFieldExposureSnapshot Sample(FireGrid grid, uint? tick) => Sample(grid, tick, null, out _);

    internal TimberbornBeaverFieldExposureSnapshot Sample(FireGrid grid, uint? tick,
        TimberbornComputeFireSimulator? simulator, out TimberbornBeaverPositionSnapshot positions)
    {
        positions = _positionProvider.GetPositions(grid);
        if (!positions.IsAvailable)
        {
            _lastSnapshot = TimberbornBeaverFieldExposureSnapshot.Unavailable(positions.UnavailableReason);
            LogSnapshot(tick, _lastSnapshot);
            return _lastSnapshot;
        }

        if (!_visualFieldSurface.State.IsBound)
        {
            _lastSnapshot = TimberbornBeaverFieldExposureSnapshot.Unavailable(
                "visual_field_surface_unbound",
                sampledBeavers: positions.Beavers.Count);
            LogSnapshot(tick, _lastSnapshot);
            return _lastSnapshot;
        }

        // No scratch storage escapes in a snapshot. A surface callback can
        // reenter sampling, so take this workspace out of circulation first.
        var scratch = _spare ?? new SampleWorkspace();
        _spare = null;
        bool settled;
        try
        {
            scratch.Collect(grid, positions);
            var readings = InspectNeighborhoods(grid, tick, simulator, scratch, out settled);
            _lastSnapshot = scratch.Snapshot(readings, positions.SkippedNoPositionApiCount);
        }
        finally
        {
            scratch.Clear();
            _spare = scratch;
        }
        LogSnapshot(tick, _lastSnapshot, settled);
        return _lastSnapshot;
    }

    public static TimberbornBeaverFieldExposureClassification Classify(
        TimberbornBeaverPositionSample beaver,
        IReadOnlyList<int> candidateCellIndices,
        IReadOnlyDictionary<int, TimberbornGpuVisualFieldSample> sampleByCell) =>
        ClassifyOwned(beaver, candidateCellIndices.ToArray(), sampleByCell);

    private static TimberbornBeaverFieldExposureClassification ClassifyOwned(
        TimberbornBeaverPositionSample beaver,
        IReadOnlyList<int> candidateCellIndices,
        IReadOnlyDictionary<int, TimberbornGpuVisualFieldSample> sampleByCell)
    {
        int sampled = 0, respiratoryCells = 0, burnCells = 0, contaminatedSmokeCells = 0;
        int toxicCells = 0, steamCells = 0, taintedAftermathCells = 0;
        float fire = 0, smoke = 0, smokeContamination = 0, steam = 0, ash = 0, ashContamination = 0;
        for (int i = 0; i < candidateCellIndices.Count; i++)
        {
            if (!sampleByCell.TryGetValue(candidateCellIndices[i], out var sample)) continue;
            sampled++;
            if (sample.Smoke >= RespiratorySmokeThreshold)
            {
                respiratoryCells++;
                if (sample.SmokeContamination > 0f) contaminatedSmokeCells++;
            }
            if (sample.Fire >= BurnFireThreshold) burnCells++;
            if (sample.Smoke >= ToxicSmokeThreshold || sample.SmokeContamination >= ToxicSmokeThreshold)
                toxicCells++;
            if (sample.Steam >= RespiratorySmokeThreshold) steamCells++;
            if (sample.Ash >= TaintedAftermathAshThreshold && sample.AshContamination > 0f &&
                sample.Fire < BurnFireThreshold)
                taintedAftermathCells++;

            fire = Math.Max(fire, sample.Fire);
            smoke = Math.Max(smoke, sample.Smoke);
            smokeContamination = Math.Max(smokeContamination, sample.SmokeContamination);
            steam = Math.Max(steam, sample.Steam);
            ash = Math.Max(ash, sample.Ash);
            ashContamination = Math.Max(ashContamination, sample.AshContamination);
        }

        return new TimberbornBeaverFieldExposureClassification(
            beaver.BeaverId,
            beaver.X,
            beaver.Y,
            beaver.Z,
            candidateCellIndices.Count,
            respiratoryCells,
            burnCells,
            contaminatedSmokeCells,
            toxicCells,
            steamCells,
            taintedAftermathCells,
            candidateCellIndices,
            sampled,
            fire,
            smoke,
            smokeContamination,
            steam,
            ash,
            ashContamination,
            beaver.WorldX,
            beaver.WorldY,
            beaver.WorldZ);
    }

    private Dictionary<int, TimberbornGpuVisualFieldSample> InspectNeighborhoods(
        FireGrid grid, uint? tick,
        TimberbornComputeFireSimulator? simulator, SampleWorkspace scratch, out bool settled)
    {
        settled = false;
        var distinct = scratch.Indices;
        var samples = scratch.Samples;
        samples.EnsureCapacity(distinct.Count);
        if (tick is not uint current || simulator is null ||
            !simulator.TrySampleSettledCells(grid, current, distinct, samples))
            return InspectSurface(distinct, samples);
#if WILDFIRE_VERIFY_PROJECTION
        var observed = InspectSurface(distinct, new(distinct.Count));
        foreach (var pair in samples)
        {
            var a = pair.Value;
            var b = observed[pair.Key];
            if (a.Tick != b.Tick || a.Source != b.Source || !Close(a.Fire, b.Fire) ||
                !Close(a.Smoke, b.Smoke) || !Close(a.Visibility, b.Visibility) || !Close(a.Ash, b.Ash) ||
                !Close(a.AtmosphericSmoke, b.AtmosphericSmoke) || !Close(a.Steam, b.Steam) ||
                !Close(a.SmokeContamination, b.SmokeContamination) || !Close(a.AshContamination, b.AshContamination))
            {
                Debug.LogError($"Resident projection mismatch {a} vs {b}");
                return observed;
            }
        }
        Debug.Log($"wildfire_resident_projection tick={current} checked={samples.Count}");
        static bool Close(float a, float b) => Math.Abs(a - b) <= 1e-5f;
#endif
        settled = true;
        return samples;
    }

    private Dictionary<int, TimberbornGpuVisualFieldSample> InspectSurface(HashSet<int> distinct,
        Dictionary<int, TimberbornGpuVisualFieldSample> samples)
    {
        // The GPU reader fetches the entire span from min to max. Sorted batches
        // keep these spans disjoint even when residents share tiles or levels.
        const int limit = TimberbornGpuVisualFieldSurface.MaxInspectionCellCount;
        int[] cells = distinct.ToArray();
        if (cells.Length > limit) Array.Sort(cells);
        for (int start = 0; start < cells.Length; start += limit)
        {
            int count = Math.Min(limit, cells.Length - start);
            var batch = new ArraySegment<int>(cells, start, count);
            foreach (var sample in _visualFieldSurface.InspectCells(batch))
                samples.TryAdd(sample.CellIndex, sample);
        }
        return samples;
    }

    // The list can be reused. Each resident's cell indices belong to the
    // published classification and must stay valid after this workspace clears.
    private sealed class SampleWorkspace
    {
        private readonly List<BeaverNeighborhood> _residents = new();
        internal readonly HashSet<int> Indices = new();
        internal readonly Dictionary<int, TimberbornGpuVisualFieldSample> Samples = new();

        internal void Collect(FireGrid grid, TimberbornBeaverPositionSnapshot positions)
        {
            BeaverNeighborhood.Collect(grid, positions, _residents);
            foreach (var resident in _residents)
            {
                var cells = resident.CellIndices;
                for (int i = 0; i < cells.Count; i++) Indices.Add(cells[i]);
            }
        }

        internal TimberbornBeaverFieldExposureSnapshot Snapshot(
            IReadOnlyDictionary<int, TimberbornGpuVisualFieldSample> readings, int skipped)
        {
            var classifications = new TimberbornBeaverFieldExposureClassification[_residents.Count];
            for (int i = 0; i < classifications.Length; i++)
            {
                var resident = _residents[i];
                classifications[i] = ClassifyOwned(resident.Beaver, resident.CellIndices, readings);
            }
            return TimberbornBeaverFieldExposureSnapshot.FromOwnedClassifications(
                sampledBeavers: classifications.Length,
                skippedNoPositionApi: skipped,
                skippedBoundedSampling: 0,
                classifications);
        }

        internal void Clear()
        {
            _residents.Clear();
            Indices.Clear();
            Samples.Clear();
        }
    }

    private void LogSnapshot(uint? tick, TimberbornBeaverFieldExposureSnapshot snapshot, bool settled = false)
    {
        BeaverExposureTrace.Sample(_logSink, tick, snapshot, settled);
        if (_logPerBeaverSamples) BeaverExposureTrace.Residents(_logSink, tick, snapshot);
    }
}

public sealed record TimberbornBeaverFieldExposureSnapshot(
    bool IsAvailable,
    int SampledBeavers,
    int ExposedBeavers,
    int RespiratoryExposureCells,
    int BurnExposureCells,
    int ContaminatedSmokeCells,
    int ToxicExposureCells,
    int SteamCells,
    int TaintedAftermathCells,
    int SkippedNoPositionApi,
    int SkippedBoundedSampling,
    string UnavailableReason,
    IReadOnlyList<TimberbornBeaverFieldExposureClassification> Classifications)
{
    public static TimberbornBeaverFieldExposureSnapshot Unavailable(
        string reason,
        int sampledBeavers = 0)
    {
        return new TimberbornBeaverFieldExposureSnapshot(
            IsAvailable: false,
            SampledBeavers: sampledBeavers,
            ExposedBeavers: 0,
            RespiratoryExposureCells: 0,
            BurnExposureCells: 0,
            ContaminatedSmokeCells: 0,
            ToxicExposureCells: 0,
            SteamCells: 0,
            TaintedAftermathCells: 0,
            SkippedNoPositionApi: 1,
            SkippedBoundedSampling: 0,
            UnavailableReason: string.IsNullOrWhiteSpace(reason) ? "unavailable" : reason,
            Classifications: Array.Empty<TimberbornBeaverFieldExposureClassification>());
    }

    public static TimberbornBeaverFieldExposureSnapshot FromClassifications(
        int sampledBeavers,
        int skippedNoPositionApi,
        int skippedBoundedSampling,
        IReadOnlyList<TimberbornBeaverFieldExposureClassification> classifications) =>
        FromOwnedClassifications(sampledBeavers, skippedNoPositionApi, skippedBoundedSampling, classifications.ToArray());

    // The sampler allocates a fresh array every step. Give it directly to
    // the snapshot so readers can retain it across later samples.
    internal static TimberbornBeaverFieldExposureSnapshot FromOwnedClassifications(
        int sampledBeavers,
        int skippedNoPositionApi,
        int skippedBoundedSampling,
        TimberbornBeaverFieldExposureClassification[] classifications)
    {
        int exposed = 0, respiratory = 0, burns = 0, contaminated = 0, toxic = 0, steam = 0, ash = 0;
        checked
        {
            foreach (var sample in classifications)
            {
                if (sample.HasExposure) exposed++;
                respiratory += sample.RespiratoryExposureCells;
                burns += sample.BurnExposureCells;
                contaminated += sample.ContaminatedSmokeCells;
                toxic += sample.ToxicExposureCells;
                steam += sample.SteamCells;
                ash += sample.TaintedAftermathCells;
            }
        }

        return new TimberbornBeaverFieldExposureSnapshot(
            IsAvailable: true,
            SampledBeavers: sampledBeavers,
            ExposedBeavers: exposed,
            RespiratoryExposureCells: respiratory,
            BurnExposureCells: burns,
            ContaminatedSmokeCells: contaminated,
            ToxicExposureCells: toxic,
            SteamCells: steam,
            TaintedAftermathCells: ash,
            SkippedNoPositionApi: skippedNoPositionApi,
            SkippedBoundedSampling: skippedBoundedSampling,
            UnavailableReason: "none",
            Classifications: classifications);
    }
}

public sealed record TimberbornBeaverFieldExposureClassification(
    string BeaverId,
    int X,
    int Y,
    int Z,
    int CandidateCellCount,
    int RespiratoryExposureCells,
    int BurnExposureCells,
    int ContaminatedSmokeCells,
    int ToxicExposureCells,
    int SteamCells,
    int TaintedAftermathCells,
    IReadOnlyList<int>? CellIndices = null,
    int SampledCellCount = 0,
    float MaxFire = 0f,
    float MaxSmoke = 0f,
    float MaxSmokeContamination = 0f,
    float MaxSteam = 0f,
    float MaxAsh = 0f,
    float MaxAshContamination = 0f,
    float WorldX = 0f,
    float WorldY = 0f,
    float WorldZ = 0f)
{
    public IReadOnlyList<int> CellIndices { get; } = CellIndices ?? Array.Empty<int>();

    public bool HasRespiratoryExposure =>
        RespiratoryExposureCells > 0 || ContaminatedSmokeCells > 0 || ToxicExposureCells > 0 || SteamCells > 0;

    public bool HasExposure => HasRespiratoryExposure || BurnExposureCells > 0 || TaintedAftermathCells > 0;
}
