using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class TimberbornBeaverFieldExposureTelemetryTests
{
    [Fact]
    public void PositionSamplesReuseIdTextOnlyWhileTheSameResidentOccupiesTheSlot()
    {
        var ids = new ResidentIdText();
        var first = Guid.Parse("01234567-89ab-cdef-0123-456789abcdef");
        var next = Guid.Parse("01234567-89ab-cdef-0123-456789abcdee");
        var original = ids.Format(0, first);
        Assert.Equal(next.ToString(), ids.Format(1, next));
        Assert.Same(original, ids.Format(0, first));

        // Death moves a survivor forward. A newborn can reuse the vacated slot.
        Assert.Equal(next.ToString(), ids.Format(0, next));
        Assert.Equal(Guid.Empty.ToString(), ids.Format(1, Guid.Empty));
        Assert.Equal(first.ToString(), original);
        Assert.Equal(first.ToString(), ids.Format(0, first));
    }

    [Fact]
    public void BeaverWorldPositionMapsUnityVerticalToFireGridZ()
    {
        FireGrid grid = new(50, 50, 23);

        TimberbornBeaverFireGridCoordinates? coordinates =
            TimberbornEntityRegistryBeaverPositionProvider.WorldToFireGridCoordinates(
                worldX: 22.9f,
                worldY: 4.1f,
                worldZ: 21.8f,
                grid);

        Assert.Equal(new TimberbornBeaverFireGridCoordinates(22, 21, 4), coordinates);
    }

    [Fact]
    public void BeaverWorldPositionOutsideFireGridReturnsNull()
    {
        FireGrid grid = new(50, 50, 23);

        TimberbornBeaverFireGridCoordinates? coordinates =
            TimberbornEntityRegistryBeaverPositionProvider.WorldToFireGridCoordinates(
                worldX: 22.9f,
                worldY: 30.1f,
                worldZ: 21.8f,
                grid);

        Assert.Null(coordinates);
    }

    [Fact]
    public void ClassifyCountsRespiratoryBurnToxicAndAftermathExposureSeparately()
    {
        FireGrid grid = new(3, 3, 1);
        IReadOnlyList<int> candidateCells = BeaverNeighborhood.CellsAround(
            grid,
            x: 1,
            y: 1,
            z: 0);
        Dictionary<int, TimberbornGpuVisualFieldSample> samples = new()
        {
            [grid.ToIndex(1, 1, 0)] = Sample(grid.ToIndex(1, 1, 0), fire: 0.2f, smoke: 0.7f, ash: 0.1f),
            [grid.ToIndex(0, 1, 0)] = Sample(grid.ToIndex(0, 1, 0), fire: 0.0f, smoke: 0.2f, ash: 0.4f),
            [grid.ToIndex(2, 1, 0)] = Sample(grid.ToIndex(2, 1, 0), fire: 0.0f, smoke: 0.0f, ash: 0.0f),
            [grid.ToIndex(1, 0, 0)] = Sample(
                grid.ToIndex(1, 0, 0),
                fire: 0.0f,
                smoke: 0.0f,
                ash: 0.0f,
                steam: 0.7f,
                smokeContamination: 0.6f),
        };

        TimberbornBeaverFieldExposureClassification classification =
            TimberbornBeaverFieldExposureTelemetry.Classify(
                new TimberbornBeaverPositionSample("beaver-1", 1, 1, 0),
                candidateCells,
                samples);

        Assert.True(classification.HasExposure);
        Assert.Equal(2, classification.RespiratoryExposureCells);
        Assert.Equal(1, classification.BurnExposureCells);
        Assert.Equal(2, classification.ToxicExposureCells);
        Assert.Equal(1, classification.TaintedAftermathCells);
        Assert.Equal(1, classification.SteamCells);
    }

    [Fact]
    public void ClassifyCountsCleanSteamWithoutTreatingItAsToxic()
    {
        FireGrid grid = new(3, 3, 1);
        IReadOnlyList<int> candidateCells = BeaverNeighborhood.CellsAround(
            grid,
            x: 1,
            y: 1,
            z: 0);
        Dictionary<int, TimberbornGpuVisualFieldSample> samples = new()
        {
            [grid.ToIndex(1, 1, 0)] = Sample(
                grid.ToIndex(1, 1, 0),
                fire: 0.0f,
                smoke: 0.0f,
                ash: 0.0f,
                steam: 0.7f,
                smokeContamination: 0.0f),
            [grid.ToIndex(0, 1, 0)] = Sample(
                grid.ToIndex(0, 1, 0),
                fire: 0.0f,
                smoke: 0.0f,
                ash: 0.0f,
                steam: 0.7f,
                smokeContamination: 0.4f),
        };

        TimberbornBeaverFieldExposureClassification classification =
            TimberbornBeaverFieldExposureTelemetry.Classify(
                new TimberbornBeaverPositionSample("beaver-1", 1, 1, 0),
                candidateCells,
                samples);

        Assert.True(classification.HasExposure);
        Assert.Equal(2, classification.SteamCells);
        Assert.Equal(0, classification.ToxicExposureCells);
    }

    [Fact]
    public void SampleReportsUnavailableWhenPositionApiIsUnavailable()
    {
        RecordingFireLogSink logSink = new();
        TimberbornBeaverFieldExposureTelemetry telemetry = new(
            new UnavailablePositionProvider(),
            new RecordingVisualFieldSurface(isBound: true),
            logSink);

        TimberbornBeaverFieldExposureSnapshot snapshot = telemetry.Sample(new FireGrid(2, 2, 1), tick: 9);

        Assert.False(snapshot.IsAvailable);
        Assert.Equal("position_missing", snapshot.UnavailableReason);
        Assert.Equal(1, snapshot.SkippedNoPositionApi);
        if (TimberbornStepLog.Enabled) Assert.Contains("available=false", logSink.InfoMessages.Single());
        else Assert.Empty(logSink.InfoMessages);
    }

    [Fact]
    public void SampleAggregatesExposureTelemetryFromVisualFieldSurface()
    {
        FireGrid grid = new(3, 3, 1);
        RecordingVisualFieldSurface surface = new(
            isBound: true,
            samplesByCell: new Dictionary<int, TimberbornGpuVisualFieldSample>
            {
                [grid.ToIndex(1, 1, 0)] = Sample(grid.ToIndex(1, 1, 0), fire: 0.2f, smoke: 0.3f, ash: 0.0f),
                [grid.ToIndex(0, 1, 0)] = Sample(grid.ToIndex(0, 1, 0), fire: 0.0f, smoke: 0.0f, ash: 0.5f),
            });
        RecordingFireLogSink logSink = new();
        TimberbornBeaverFieldExposureTelemetry telemetry = new(
            new StaticPositionProvider([new TimberbornBeaverPositionSample("beaver-1", 1, 1, 0)]),
            surface,
            logSink);

        TimberbornBeaverFieldExposureSnapshot snapshot = telemetry.Sample(grid, tick: 11);

        Assert.True(snapshot.IsAvailable);
        Assert.Equal(1, snapshot.SampledBeavers);
        Assert.Equal(1, snapshot.ExposedBeavers);
        Assert.Equal(1, snapshot.RespiratoryExposureCells);
        Assert.Equal(1, snapshot.BurnExposureCells);
        Assert.Equal(1, snapshot.TaintedAftermathCells);
        Assert.Equal(9, surface.LastInspectedCellIndices.Count);
        if (!TimberbornStepLog.Enabled) Assert.Empty(logSink.InfoMessages);
        else
        {
            string aggregateLog = logSink.InfoMessages.Single(static message =>
                message.StartsWith(
                    "wildfire_timberborn_beaver_field_exposure_sampled ",
                    StringComparison.Ordinal));
            Assert.Contains("steam_cells=0", aggregateLog);
        }
        Assert.DoesNotContain(logSink.InfoMessages, static message =>
            message.StartsWith(
                "wildfire_timberborn_beaver_field_exposure_beaver_sampled ",
                StringComparison.Ordinal));
    }

    [Fact]
    public void SampleCanLogPerBeaverExposureDetailsForQaProfiling()
    {
        FireGrid grid = new(3, 3, 1);
        RecordingVisualFieldSurface surface = new(
            isBound: true,
            samplesByCell: new Dictionary<int, TimberbornGpuVisualFieldSample>
            {
                [grid.ToIndex(1, 1, 0)] = Sample(grid.ToIndex(1, 1, 0), fire: 0.2f, smoke: 0.3f, ash: 0.0f),
            });
        RecordingFireLogSink logSink = new();
        TimberbornBeaverFieldExposureTelemetry telemetry = new(
            new StaticPositionProvider([new TimberbornBeaverPositionSample("beaver-1", 1, 1, 0)]),
            surface,
            logSink,
            logPerBeaverSamples: true);

        telemetry.Sample(grid, tick: 11);

        string beaverLog = logSink.InfoMessages.Single(static message =>
            message.StartsWith(
                "wildfire_timberborn_beaver_field_exposure_beaver_sampled ",
                StringComparison.Ordinal));
        Assert.Contains("beaver_id=beaver-1", beaverLog);
        Assert.Contains("max_smoke=0.3", beaverLog);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryResidentSeesTheWholeNeighborhoodAcrossBoundedReads(bool reverse)
    {
        FireGrid grid = new(87, 3, 1);
        var residents = Enumerable.Range(0, 29)
            .Select(i => new TimberbornBeaverPositionSample($"beaver-{i}", 1 + (i * 3), 1, 0))
            .Append(new("neighbor", 85, 1, 0))
            .ToArray();
        if (reverse) Array.Reverse(residents);

        // Two occupants share a neighborhood split across the read boundary.
        var samples = Enumerable.Range(0, 261).ToDictionary(i => i,
            i => Sample(i, fire: i == 260 ? 1f : 0f, smoke: i == 85 ? 1f : 0f, ash: 0));
        RecordingVisualFieldSurface surface = new(true, samples);
        TimberbornBeaverFieldExposureTelemetry telemetry = new(
            new StaticPositionProvider(residents), surface, new RecordingFireLogSink());

        var snapshot = telemetry.Sample(grid, tick: 12);

        Assert.True(snapshot.IsAvailable);
        Assert.Equal(new[] { 256, 5 }, surface.Reads.Select(read => read.Count));
        Assert.Equal(Enumerable.Range(0, 261), surface.Reads.SelectMany(read => read));
        Assert.Equal(residents.Select(b => b.BeaverId), snapshot.Classifications.Select(c => c.BeaverId));
        Assert.Equal(30, snapshot.SampledBeavers);
        Assert.Equal(0, snapshot.SkippedBoundedSampling);
        Assert.Equal(2, snapshot.ExposedBeavers);
        Assert.All(snapshot.Classifications, c =>
        {
            Assert.Equal(9, c.SampledCellCount);
            int expected = c.X == 85 ? 1 : 0;
            Assert.Equal(expected, c.BurnExposureCells);
            Assert.Equal(expected, c.RespiratoryExposureCells);
        });
    }

    [Theory]
    [InlineData(29)]
    [InlineData(233)]
    [InlineData(512)]
    public void StationaryResidentsKeepFullCoverageOnEveryTick(int population)
    {
        // Spacing by three gives every resident nine distinct cells.
        var grid = new FireGrid(3 * population, 3, 1);
        var people = Enumerable.Range(0, population)
            .Select(i => new TimberbornBeaverPositionSample($"resident-{i}", 3 * i + 1, 1, 0)).ToArray();
        var cells = Enumerable.Range(0, grid.CellCount).ToDictionary(i => i,
            i => Sample(i, fire: i == grid.CellCount - 1 ? 1 : 0, smoke: 0, ash: 0));
        var surface = new RecordingVisualFieldSurface(true, cells);
        var telemetry = new TimberbornBeaverFieldExposureTelemetry(
            new StaticPositionProvider(people), surface, new RecordingFireLogSink());

        for (uint tick = 1; tick <= 100; tick++)
        {
            if (tick == 51) Array.Reverse(people);
            surface.Reads.Clear();
            var snapshot = telemetry.Sample(grid, tick);
            Assert.Equal(0, snapshot.SkippedBoundedSampling);
            Assert.Equal(population, snapshot.SampledBeavers);
            Assert.Equal(people.Select(p => p.BeaverId), snapshot.Classifications.Select(c => c.BeaverId));
            Assert.True(snapshot.Classifications.All(c => c.SampledCellCount == 9));
            Assert.Equal($"resident-{population - 1}", Assert.Single(snapshot.Classifications, c => c.HasExposure).BeaverId);
            Assert.All(surface.Reads, batch => Assert.InRange(batch.Count, 1, 256));
            Assert.Equal(grid.CellCount, surface.Reads.Sum(batch => batch.Count));
        }
    }

    [Fact]
    public void NestedSurfaceReadKeepsEachResidentsOriginalLocationAndDose()
    {
        var grid = new FireGrid(5, 1, 1);
        var residents = new[] { new TimberbornBeaverPositionSample("adult", 0, 0, 0) };
        var surface = new RecordingVisualFieldSurface(true, new Dictionary<int, TimberbornGpuVisualFieldSample>
        {
            [0] = Sample(0, fire: 1, smoke: 0, ash: 0),
            [4] = Sample(4, fire: 0, smoke: 1, ash: 0),
        });
        var telemetry = new TimberbornBeaverFieldExposureTelemetry(
            new StaticPositionProvider(residents), surface, new RecordingFireLogSink());

        TimberbornBeaverFieldExposureSnapshot? nested = null;
        surface.BeforeRead = () =>
        {
            surface.BeforeRead = null;
            residents[0] = residents[0] with { X = 4 };
            nested = telemetry.Sample(grid, 2);
        };
        var outer = telemetry.Sample(grid, 1);

        Assert.Same(outer, telemetry.LastSnapshot);
        Assert.Equal([0, 1], Assert.Single(outer.Classifications).CellIndices);
        Assert.Equal(1, outer.BurnExposureCells);
        Assert.Equal(0, outer.RespiratoryExposureCells);
        Assert.NotNull(nested);
        Assert.Equal([3, 4], Assert.Single(nested.Classifications).CellIndices);
        Assert.Equal(0, nested.BurnExposureCells);
        Assert.Equal(1, nested.RespiratoryExposureCells);
    }

    [Fact]
    public void ASecondReadingCannotInheritOrOverwriteThePreviousNeighborhood()
    {
        var residents = new[] { new TimberbornBeaverPositionSample("adult", 0, 0, 0) };
        var samples = new Dictionary<int, TimberbornGpuVisualFieldSample> { [0] = Sample(0, 1, 1, 0) };
        var surface = new RecordingVisualFieldSurface(true, samples);
        var telemetry = new TimberbornBeaverFieldExposureTelemetry(
            new StaticPositionProvider(residents), surface, new RecordingFireLogSink());
        var grid = new FireGrid(5, 1, 1);
        var first = telemetry.Sample(grid, 1);
        samples.Clear();
        var clear = telemetry.Sample(grid, 2);
        residents[0] = residents[0] with { X = 4 };
        var moved = telemetry.Sample(grid, 3);

        Assert.Equal(0, Assert.Single(clear.Classifications).SampledCellCount);
        Assert.Equal(0, clear.ExposedBeavers);
        Assert.Equal([3, 4], surface.LastInspectedCellIndices.Order());
        Assert.Equal([3, 4], Assert.Single(moved.Classifications).CellIndices);
        var original = Assert.Single(first.Classifications);
        Assert.Equal([0, 1], original.CellIndices);
        Assert.Equal(1, original.BurnExposureCells);
    }

    private static TimberbornGpuVisualFieldSample Sample(
        int cellIndex,
        float fire,
        float smoke,
        float ash,
        float steam = 0f,
        float? smokeContamination = null,
        float? ashContamination = null)
    {
        return new TimberbornGpuVisualFieldSample(
            CellIndex: cellIndex,
            Tick: 1,
            Fire: fire,
            Smoke: smoke,
            Ash: ash,
            Visibility: 1f,
            Steam: steam,
            SmokeContamination: smokeContamination ??
                (smoke >= TimberbornBeaverFieldExposureTelemetry.ToxicSmokeThreshold ? smoke : 0f),
            AshContamination: ashContamination ??
                (ash >= TimberbornBeaverFieldExposureTelemetry.TaintedAftermathAshThreshold ? ash : 0f));
    }

    private sealed class StaticPositionProvider(
        IReadOnlyList<TimberbornBeaverPositionSample> positions) : ITimberbornBeaverPositionProvider
    {
        public TimberbornBeaverPositionSnapshot GetPositions(FireGrid grid)
        {
            return TimberbornBeaverPositionSnapshot.Available(positions);
        }
    }

    private sealed class UnavailablePositionProvider : ITimberbornBeaverPositionProvider
    {
        public TimberbornBeaverPositionSnapshot GetPositions(FireGrid grid)
        {
            return TimberbornBeaverPositionSnapshot.Unavailable("position_missing");
        }
    }

    private sealed class RecordingVisualFieldSurface(
        bool isBound,
        IReadOnlyDictionary<int, TimberbornGpuVisualFieldSample>? samplesByCell = null) : ITimberbornGpuVisualFieldSurface
    {
        private readonly IReadOnlyDictionary<int, TimberbornGpuVisualFieldSample> _samplesByCell =
            samplesByCell ?? new Dictionary<int, TimberbornGpuVisualFieldSample>();

        public Action? BeforeRead { get; set; }
        public List<IReadOnlyList<int>> Reads { get; } = [];
        public IReadOnlyList<int> LastInspectedCellIndices { get; private set; } = [];

        public TimberbornGpuVisualFieldSurfaceState State { get; } = isBound
            ? new TimberbornGpuVisualFieldSurfaceState(
                IsBound: true,
                Width: 3,
                Height: 3,
                Depth: 1,
                CellCount: 9,
                StrideBytes: 16,
                Channels: TimberbornGpuVisualFieldChannels.All,
                LastUpdatedTick: 1)
            : TimberbornGpuVisualFieldSurfaceState.Unbound;

        public bool TryGetBinding(out TimberbornGpuVisualFieldSurfaceBinding binding)
        {
            binding = null!;
            return false;
        }

        public void Bind(TimberbornGpuVisualFieldSurfaceBinding binding)
        {
        }

        public void MarkUpdated(uint tick)
        {
        }

        public IReadOnlyList<TimberbornGpuVisualFieldSample> InspectCells(IReadOnlyList<int> cellIndices)
        {
            BeforeRead?.Invoke();
            LastInspectedCellIndices = cellIndices.ToArray();
            Reads.Add(LastInspectedCellIndices);
            return cellIndices
                .Where(_samplesByCell.ContainsKey)
                .Select(cellIndex => _samplesByCell[cellIndex])
                .ToArray();
        }

        public TimberbornSmokeHeightTelemetry SnapshotSmokeHeight()
        {
            return TimberbornSmokeHeightTelemetry.Empty;
        }

        public void Unbind()
        {
        }
    }

    private sealed class RecordingFireLogSink : ITimberbornFireLogSink
    {
        public List<string> InfoMessages { get; } = [];

        public void Info(string message)
        {
            InfoMessages.Add(message);
        }

        public void Warning(string message)
        {
        }
    }
}
