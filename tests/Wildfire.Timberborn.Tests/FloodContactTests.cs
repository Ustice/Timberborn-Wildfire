using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class FloodContactTests
{
    private static readonly ushort Fuel = PackedCell.Pack(7, 0, 3, 0, 1, 0);

    [Fact]
    public void OnlyContactedOwnedFuelGetsWetIncludingElevatedBadwater()
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(1, 1, 6), [], [], [
            new(0, 0, 0, 2, .01f, 0, 100), new(0, 0, 2, 6, 3, .9f, 0)]);
        var sim = Snapshot(capture.Grid, [Fuel, Fuel, Fuel, Fuel, 0, Fuel], [1, 2, 3, 0, 4, 5]);
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, capture, sim, null);
        Assert.Equal(new FireSimChange[] { new(0, SetWater: 3), new(2, SetWater: 3) }, changes);
        changes.Clear();
        var drained = new TimberbornInitialEnvironmentCapture(capture.Grid, [], [], [new(0, 0, 0, 6, 0, 0, 20)]);
        TimberbornFloodContact.Append(changes, drained, sim, null);
        Assert.Empty(changes);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(7, 3, false)]
    [InlineData(7, 1, true)]
    public void HandoffUsesIncomingFuelAndDestinationWater(int fuel, int water, bool wetMoved)
    {
        var capture = new TimberbornInitialEnvironmentCapture(new(3, 1, 1), [], [], [
            new(0, 0, 0, 1, .5f, 0, 0), new(1, 0, 0, 1, .5f, 0, 0), new(2, 0, 0, 1, .5f, 0, 0)]);
        var sim = Snapshot(capture.Grid, [PackedCell.SetFuel(Fuel, fuel), PackedCell.SetWater(0, water), 0], [1, 0, 0]);
        var handoff = new FireSimMaterialHandoffBatch(1, [
            FireSimMaterialHandoffRequest.Remove(0, new(1, 1), false),
            FireSimMaterialHandoffRequest.RestoreCaptured(1, default, new(1, 1), 0),
            FireSimMaterialHandoffRequest.Fresh(2, default, new(2, 1),
                new(WildfireMaterialClass.Tree, 8, WildfireAshQuality.Fertile, WildfireContaminationBehavior.None, 8, 3, 1))]);
        List<FireSimChange> changes = [];
        TimberbornFloodContact.Append(changes, capture, sim, handoff);
        Assert.Equal(wetMoved ? new[] { 1, 2 } : new[] { 2 }, changes.Select(c => c.CellIndex));
    }

    private static FireSimSnapshot Snapshot(FireGrid grid, ushort[] cells, uint[] targets) =>
        new(1, grid, 0, FireSimParameters.Default, 0, cells, new uint[cells.Length], new uint[cells.Length],
            targets, targets.Select(id => id == 0 ? 0u : 1u).ToArray(), new(0, [], []), []);
}
