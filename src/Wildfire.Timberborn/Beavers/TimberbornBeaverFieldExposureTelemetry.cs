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
    private ResidentSamples? _spare;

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
        var scratch = _spare ?? new ResidentSamples();
        _spare = null;
        bool settled;
        try
        {
            scratch.Collect(grid, positions);
            _lastSnapshot = InspectNeighborhoods(grid, tick, simulator, scratch, out settled);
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
        IReadOnlyDictionary<int, TimberbornGpuVisualFieldSample> sampleByCell)
    {
        var cells = candidateCellIndices.ToArray();
        var exposure = new NeighborhoodExposure();
        foreach (int index in cells)
            if (sampleByCell.TryGetValue(index, out var sample))
                exposure.Include(VisualFieldReading.From(sample));
        return exposure.Classify(beaver, cells);
    }

    private TimberbornBeaverFieldExposureSnapshot InspectNeighborhoods(FireGrid grid, uint? tick,
        TimberbornComputeFireSimulator? simulator, ResidentSamples scratch, out bool settled)
    {
        if (tick is uint current && simulator is not null &&
            simulator.ResidentField(grid, current) is { Available: true } field)
        {
            var snapshot = scratch.Snapshot(field);
            settled = true;
#if WILDFIRE_VERIFY_PROJECTION
            if (!VerifyProjection(current, scratch))
            {
                settled = false;
                return scratch.Snapshot();
            }
#endif
            return snapshot;
        }

        settled = false;
        foreach (var sample in InspectSurface(scratch.DistinctCells()))
            scratch.Samples.TryAdd(sample.CellIndex, VisualFieldReading.From(sample));
        return scratch.Snapshot();
    }

#if WILDFIRE_VERIFY_PROJECTION
    private bool VerifyProjection(uint current, ResidentSamples scratch)
    {
        var distinct = scratch.DistinctCells();
        var samples = scratch.Samples;
        if (samples.Count != distinct.Count) throw new InvalidOperationException("Incomplete resident projection.");
        var observed = new Dictionary<int, TimberbornGpuVisualFieldSample>(distinct.Count);
        foreach (var sample in InspectSurface(distinct))
            observed.TryAdd(sample.CellIndex, sample);
        foreach (var pair in samples)
        {
            var a = pair.Value.At(pair.Key, current);
            var b = observed[pair.Key];
            if (a.Tick != b.Tick || a.Source != b.Source || !Close(a.Fire, b.Fire) ||
                !Close(a.Smoke, b.Smoke) || !Close(a.Visibility, b.Visibility) || !Close(a.Ash, b.Ash) ||
                !Close(a.AtmosphericSmoke, b.AtmosphericSmoke) || !Close(a.Steam, b.Steam) ||
                !Close(a.SmokeContamination, b.SmokeContamination) || !Close(a.AshContamination, b.AshContamination))
            {
                Debug.LogError($"Resident projection mismatch {a} vs {b}");
                samples.Clear();
                foreach (var row in observed)
                    samples.Add(row.Key, VisualFieldReading.From(row.Value));
                return false;
            }
        }
        Debug.Log($"wildfire_resident_projection tick={current} checked={samples.Count}");
        static bool Close(float a, float b) => Math.Abs(a - b) <= 1e-5f;
        return true;
    }
#endif

    private IEnumerable<TimberbornGpuVisualFieldSample> InspectSurface(HashSet<int> distinct)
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
                yield return sample;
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
