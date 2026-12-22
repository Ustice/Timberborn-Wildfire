using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed partial class TimberbornQaCommandBridgeTests
{
    [Fact]
    public void PlacedTargetSearchSkipsUnavailableAndFailedLookupsAndStopsAtFirstMatch()
    {
        var simulator = new RecordingFireSimulator(width: 4, height: 3, depth: 2);
        var log = new RecordingFireLogSink();
        using var fire = new TimberbornFireSystem(simulator, new TimberbornFireCellMapper(), log);
        var tunnels = new TunnelSearch();

        var result = fire.Qa.QueueQaDeltaStimulus("tunnel", tunnelFireTargetApi: tunnels);

        Assert.Equal([0, 1, 2, 3, 4], tunnels.Visited);
        Assert.Equal(5, result.DirectTargetScannedCellCount);
        Assert.Equal("tunnel:placed", result.DirectTargetStableId);
        Assert.Equal((0, 1, 0), (result.X, result.Y, result.Z));
        Assert.Equal(4, Assert.Single(simulator.RegisteredChanges).CellIndex);
        Assert.Contains("selector=tunnel cell_index=2 exception_type=InvalidOperationException",
            Assert.Single(log.WarningMessages));
    }

    private sealed class TunnelSearch : ITimberbornTunnelFireTargetApi
    {
        public List<int> Visited { get; } = [];

        public TimberbornTunnelFireTarget? ResolveTarget(TimberbornTunnelFireConsequence consequence)
        {
            Visited.Add(consequence.CellIndex);
            return consequence.CellIndex switch
            {
                1 => new("tunnel-unavailable:1", 1, 0, false, false, false),
                2 => throw new InvalidOperationException(),
                4 => new("tunnel:placed", 4, 0, true, true, false),
                _ => null,
            };
        }

        public TimberbornTunnelNativeExplodeResult ExplodeNative(TimberbornTunnelFireTarget target) =>
            throw new NotSupportedException();
    }

    [Theory]
    [InlineData("storage", 4)]
    [InlineData("building", 7)]
    [InlineData("district-center", 1)]
    public void StorageAndOrdinaryBuildingsHaveDistinctProbePriorities(string selector, int expectedCell)
    {
        var simulator = new RecordingFireSimulator(width: 4, height: 3, depth: 1);
        using var fire = CreateInitializedFireSystem(simulator);
        var targets = new[]
        {
            Structure("a", "MediumTank", 0, 0),
            Structure("b", "LargeWarehouse", 14, 4),
            Structure("c", "DistrictCenter", 1, 1),
            Structure("d", "LargePowerWheel", 9, 7),
        }.ToDictionary(state => state.TargetKey);

        var result = fire.Qa.QueueQaDeltaStimulus(selector, targets);

        Assert.Equal(expectedCell, result.CellIndex);
        Assert.Equal(expectedCell, Assert.Single(simulator.RegisteredChanges).CellIndex);

        static TimberbornBurnDamageTargetState Structure(string id, string spec, int capacity, int cell) =>
            CreateBurnDamageState(id, spec, TimberbornBurnDamageTargetKind.Structure, 10, 3, capacity, 0, [cell]);
    }

    [Theory]
    [InlineData(TimberbornQaFieldTargetSelectors.Default, false, 7, null)]
    [InlineData("crop", false, 7, "a")]
    [InlineData(TimberbornQaFieldTargetSelectors.Default, true, 14, null)]
    [InlineData("crop", true, 14, "b")]
    public void CropCommandsPreferSelectionThenDistanceThenCellThenOwner(
        string selector, bool selected, int expectedCell, string? expectedOwner)
    {
        var simulator = new RecordingFireSimulator(width: 5, height: 5, depth: 1);
        using var fire = CreateInitializedFireSystem(simulator);
        // 7 and 11 are both one step from center. Two owners share cell 7.
        var targets = new[]
        {
            CreateOrganicBurnDamageState("b", "Carrot", TimberbornBurnDamageTargetKind.Crop, [14, 7, 7], []),
            CreateOrganicBurnDamageState("a", "Carrot", TimberbornBurnDamageTargetKind.Crop, [11, 7], []),
            CreateOrganicBurnDamageState("tree", "Oak", TimberbornBurnDamageTargetKind.Resource, [12], ["Log"]),
        }.ToDictionary(state => state.TargetKey);

        var result = fire.Qa.QueueQaDeltaStimulus(selector, targets,
            selectedCropTarget: selected ? new(14, 4, 2, 0, "selected") : null);

        Assert.Equal(expectedCell, result.CellIndex);
        Assert.Equal(expectedOwner, result.BurnDamageTargetKey);
        Assert.Equal(selected ? "selected" : "registered_crop_target", result.TargetSource);
        Assert.Equal(3, result.RegisteredBurnDamageTargetCount);
        Assert.Equal(2, result.RegisteredCropBurnTargetCount);
        Assert.Equal(3, result.RegisteredCropBurnOwnedCellCount);
        Assert.Equal(expectedCell, Assert.Single(simulator.RegisteredChanges).CellIndex);
    }
}
