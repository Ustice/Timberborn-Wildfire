using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed class TimberbornExplosiveInfrastructureConsequenceTests
{
    [Fact]
    public void NativeBlastRadiusApiProcessesTimberbornRadiusBucketsAsReadOnlyTileSets()
    {
        string source = ReadTimberbornSource("TimberbornExplosiveInfrastructureConsequences.cs");

        Assert.Contains("Dictionary<int, HashSet<Vector3Int>>", source, StringComparison.Ordinal);
        Assert.Contains(".OrderBy(static radiusGroup => radiusGroup.Key)", source, StringComparison.Ordinal);
        Assert.Contains("radiusGroup.Value.AsReadOnlyHashSet()", source, StringComparison.Ordinal);
        Assert.DoesNotContain("new[] { affectedTiles }", source, StringComparison.Ordinal);
    }

    [Fact]
    public void SinkSkipsExposureWhenSettingDisabled()
    {
        RecordingExplosiveTargetApi targetApi = new(Target(depth: 1));
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(enabled: false),
            targetApi);

        TimberbornExplosiveInfrastructureConsequenceSummary summary = sink.ApplyConsequences(
            1,
            [Decision(12, heat: 3)]);

        Assert.Equal(1, summary.ConsideredDeltaCount);
        Assert.Equal(1, summary.SkippedSettingDisabledCount);
        Assert.Equal(0, summary.TriggeredTargetCount);
        Assert.Empty(targetApi.ResolvedConsequences);
    }

    [Fact]
    public void SinkTracksSustainedThresholdWithoutAddingHeat()
    {
        RecordingExplosiveTargetApi targetApi = new(Target(depth: 2));
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(thresholdTicks: 2),
            targetApi);

        TimberbornExplosiveInfrastructureConsequenceSummary firstSummary = sink.ApplyConsequences(
            7,
            [Decision(12, heat: 3)]);
        TimberbornExplosiveInfrastructureConsequenceSummary secondSummary = sink.ApplyConsequences(
            8,
            [Decision(12, heat: 4)]);

        Assert.Equal(0, firstSummary.TriggeredTargetCount);
        Assert.Equal(1, secondSummary.ArmedTargetCount);
        Assert.Equal(1, secondSummary.TriggeredTargetCount);
        Assert.Equal(0, secondSummary.HeatPulseCellCount);
        Assert.Equal(2, secondSummary.LastTriggeredDepth);
    }

    [Fact]
    public void SinkTracksSustainedThresholdAcrossVolatileNativeStableIds()
    {
        RecordingExplosiveTargetApi targetApi = new(
            Target(depth: 2, canTriggerNative: true),
            stableIdByResolve: index => $"dynamite:volatile-{index}");
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(thresholdTicks: 2, nativeEnabled: false),
            targetApi);

        TimberbornExplosiveInfrastructureConsequenceSummary firstSummary = sink.ApplyConsequences(
            7,
            [Decision(12, heat: 3)]);
        TimberbornExplosiveInfrastructureConsequenceSummary secondSummary = sink.ApplyConsequences(
            8,
            [Decision(12, heat: 4)]);

        Assert.Equal(1, firstSummary.MatchedTargetCellCount);
        Assert.Equal(0, firstSummary.TriggeredTargetCount);
        Assert.Equal(1, secondSummary.ArmedTargetCount);
        Assert.Equal(1, secondSummary.TriggeredTargetCount);
        Assert.Equal(0, secondSummary.HeatPulseCellCount);
        Assert.Equal(0, targetApi.NativeTriggerCalls);
    }

    [Fact]
    public void SinkCountsVolatileDuplicateExposureOnlyOncePerDispatch()
    {
        RecordingExplosiveTargetApi targetApi = new(
            Target(depth: 2, canTriggerNative: true),
            stableIdByResolve: index => $"dynamite:volatile-{index}");
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(thresholdTicks: 2, nativeEnabled: false),
            targetApi);

        TimberbornExplosiveInfrastructureConsequenceSummary firstSummary = sink.ApplyConsequences(
            7,
            [
                Decision(12, heat: 3),
                Decision(12, heat: 4),
            ]);
        TimberbornExplosiveInfrastructureConsequenceSummary secondSummary = sink.ApplyConsequences(
            8,
            [Decision(12, heat: 4)]);

        Assert.Equal(2, firstSummary.MatchedTargetCellCount);
        Assert.Equal(0, firstSummary.TriggeredTargetCount);
        Assert.Equal(1, secondSummary.TriggeredTargetCount);
        Assert.Equal(0, targetApi.NativeTriggerCalls);
    }

    [Fact]
    public void SinkSuppressesDuplicateCellsForSameDynamiteTarget()
    {
        TimberbornExplosiveInfrastructureTarget target = Target(depth: 3);
        RecordingExplosiveTargetApi targetApi = new(target);
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(thresholdTicks: 1),
            targetApi);

        TimberbornExplosiveInfrastructureConsequenceSummary summary = sink.ApplyConsequences(
            9,
            [
                Decision(12, heat: 3),
                Decision(13, heat: 8),
            ]);

        Assert.Equal(2, summary.MatchedTargetCellCount);
        Assert.Equal(1, summary.DuplicateTargetSuppressedCount);
        Assert.Equal(1, summary.TriggeredTargetCount);
        Assert.Equal(13, targetApi.ResolvedConsequences[1].CellIndex);
    }

    [Fact]
    public void SinkCallsNativeWrapperOnlyWhenEnabledAndAvailable()
    {
        RecordingExplosiveTargetApi targetApi = new(Target(depth: 1, canTriggerNative: true));
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(thresholdTicks: 1, nativeEnabled: true),
            targetApi);

        TimberbornExplosiveInfrastructureConsequenceSummary summary = sink.ApplyConsequences(
            10,
            [Decision(12, heat: 10)]);

        Assert.Equal(1, summary.NativeTriggeredTargetCount);
        Assert.Equal(0, summary.HeatPulseCellCount);
        Assert.Equal(1, targetApi.NativeTriggerCalls);
    }

    [Fact]
    public void DisabledNativeTriggerDoesNotAddHeatOrCallWrapper()
    {
        RecordingExplosiveTargetApi targetApi = new(Target(depth: 1, canTriggerNative: true));
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(thresholdTicks: 1, nativeEnabled: false),
            targetApi);

        TimberbornExplosiveInfrastructureConsequenceSummary summary = sink.ApplyConsequences(
            10,
            [Decision(12, heat: 10)]);

        Assert.Equal(1, summary.TriggeredTargetCount);
        Assert.Equal(0, summary.HeatPulseCellCount);
        Assert.Equal(0, summary.NativeTriggeredTargetCount);
        Assert.Equal(0, targetApi.NativeTriggerCalls);
    }

    [Fact]
    public void SinkFailsLoudlyWhenNativeWrapperUnavailable()
    {
        RecordingExplosiveTargetApi targetApi = new(Target(depth: 1, canTriggerNative: false));
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(thresholdTicks: 1, nativeEnabled: true),
            targetApi);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => sink.ApplyConsequences(
            10,
            [Decision(12, heat: 10)]));

        Assert.Contains("Native dynamite trigger is not enabled", exception.Message);
        Assert.Equal(0, targetApi.NativeTriggerCalls);
    }

    [Fact]
    public void SinkFailsLoudlyOnNativeWrapperFailure()
    {
        RecordingExplosiveTargetApi targetApi = new(
            Target(depth: 1, canTriggerNative: true),
            throwOnNativeTrigger: true);
        TimberbornExplosiveInfrastructureConsequenceSink sink = new(
            () => Settings(thresholdTicks: 1, nativeEnabled: true),
            targetApi);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => sink.ApplyConsequences(
            10,
            [Decision(12, heat: 10)]));

        Assert.Contains("native trigger failed", exception.Message);
        Assert.Equal(1, targetApi.NativeTriggerCalls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    public void StorageBlastSmokesOnceWithoutChangingContaminationOrAcceptingDynamite(int heat)
    {
        FireGrid grid = new(3, 3, 3);
        var placed = Target(depth: 1, cellIndex: grid.ToIndex(1, 1, 1));
        var stored = placed with { Kind = TimberbornExplosiveInfrastructureKind.StoredGoods };
        var changes = TimberbornQueuedFireSimHeatPulseSink.StoredBlastChanges(grid, stored, heat, 1);
        Assert.Equal(heat > 0 ? 7 : 1, changes.Length);
        var center = Assert.Single(changes, change => change.SetSmoke.HasValue);
        Assert.Equal(new FireSimChange(stored.CellIndex, AddHeat: heat > 0 ? (byte)heat : null, SetSmoke: 7), center);
        Assert.All(changes, change => Assert.Null(change.SetSmokeContamination));
        Assert.Empty(TimberbornQueuedFireSimHeatPulseSink.StoredBlastChanges(grid, placed, heat, 1));
    }

    [Fact]
    public void HeatPulseCreatesBoundedThreeDimensionalNeighborShell()
    {
        FireGrid grid = new(3, 3, 3);
        int origin = grid.ToIndex(1, 1, 1);

        FireSimChange[] changes = TimberbornQueuedFireSimHeatPulseSink.CreatePulseChanges(
            grid,
            origin,
            pulseHeat: 12,
            pulseRadius: 1);

        int[] expected =
        [
            grid.ToIndex(1, 1, 1),
            grid.ToIndex(0, 1, 1),
            grid.ToIndex(2, 1, 1),
            grid.ToIndex(1, 0, 1),
            grid.ToIndex(1, 2, 1),
            grid.ToIndex(1, 1, 0),
            grid.ToIndex(1, 1, 2),
        ];
        Assert.Equal(expected.OrderBy(static value => value), changes.Select(static change => change.CellIndex).Order());
        Assert.All(changes, static change => Assert.Equal((byte?)12, change.AddHeat));
    }

    [Fact]
    public void DeltaConsumerRoutesExplosiveTelemetry()
    {
        RecordingExplosiveTargetApi targetApi = new(Target(depth: 1));
        TimberbornFireDeltaConsumer consumer = new(
            new RecordingFireLogSink(),
            new TimberbornFireDeltaConsumerSinks(
                explosiveInfrastructureConsequenceSink: new TimberbornExplosiveInfrastructureConsequenceSink(
                    () => Settings(thresholdTicks: 1),
                    targetApi)));

        TimberbornFireDeltaConsumerSummary summary = consumer.Consume(
            11,
            [new CellDelta(12, Cell(heat: 0), Cell(heat: 10))]);

        Assert.Equal(1, summary.ExplosiveInfrastructureConsideredDeltaCount);
        Assert.Equal(1, summary.ExplosiveInfrastructureTriggeredTargetCount);
        Assert.Equal(0, summary.ExplosiveInfrastructureHeatPulseCellCount);
    }

    private static TimberbornExplosiveInfrastructureConsequenceSettings Settings(
        bool enabled = true,
        bool nativeEnabled = false,
        int thresholdTicks = 1,
        int pulseHeat = 10,
        int pulseRadius = 1)
    {
        return new TimberbornExplosiveInfrastructureConsequenceSettings(
            enabled,
            nativeEnabled,
            thresholdTicks,
            pulseHeat,
            pulseRadius);
    }

    private static TimberbornExplosiveInfrastructureTarget Target(
        int depth,
        bool canTriggerNative = false,
        string stableId = "dynamite-1",
        int cellIndex = 12)
    {
        return new TimberbornExplosiveInfrastructureTarget(
            stableId,
            TimberbornExplosiveInfrastructureKind.Dynamite,
            cellIndex,
            depth,
            canTriggerNative);
    }

    private static TimberbornFireCellDeltaDecision Decision(int cellIndex, int heat)
    {
        return TimberbornFireCellDeltaDecision.FromDelta(
            new CellDelta(cellIndex, Cell(heat: 0), Cell(heat)));
    }

    private static ushort Cell(int heat)
    {
        return PackedCell.Pack(fuel: 0, heat, flammability: 0, water: 0, terrain: 1, burningLevel: 0);
    }

    private static string ReadTimberbornSource(string fileName)
    {
        string root = FindRepoRoot();
        string timberbornRoot = Path.Combine(root, "src", "Wildfire.Timberborn");
        string path = Directory
            .EnumerateFiles(timberbornRoot, fileName, SearchOption.AllDirectories)
            .First();
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Wildfire.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }

    private sealed class RecordingExplosiveTargetApi(
        TimberbornExplosiveInfrastructureTarget? target,
        bool throwOnNativeTrigger = false,
        Func<int, string>? stableIdByResolve = null)
        : ITimberbornExplosiveInfrastructureTargetApi
    {
        public List<TimberbornExplosiveInfrastructureConsequence> ResolvedConsequences { get; } = [];

        public int NativeTriggerCalls { get; private set; }

        public TimberbornExplosiveInfrastructureTarget? ResolveTarget(
            TimberbornExplosiveInfrastructureConsequence consequence)
        {
            ResolvedConsequences.Add(consequence);
            return target is null
                ? null
                : target with
                {
                    StableId = stableIdByResolve?.Invoke(ResolvedConsequences.Count) ?? target.StableId,
                    CellIndex = consequence.CellIndex,
                };
        }

        public TimberbornExplosiveInfrastructureNativeTriggerResult TriggerNative(
            TimberbornExplosiveInfrastructureTarget triggerTarget,
            int delayTicks)
        {
            NativeTriggerCalls++;
            if (throwOnNativeTrigger)
            {
                throw new InvalidOperationException("native trigger failed");
            }

            return new TimberbornExplosiveInfrastructureNativeTriggerResult(
                TimberbornExplosiveInfrastructureNativeTriggerStatus.Triggered);
        }
    }

    private sealed class RecordingFireLogSink : ITimberbornFireLogSink
    {
        public void Info(string message)
        {
        }

        public void Warning(string message)
        {
        }
    }
}
