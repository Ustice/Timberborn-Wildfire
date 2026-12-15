using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class AshWashoutShaderTests
{
    [UnityShaderFact]
    public void OrderedWashoutsReportContaminationAndCannotRemoveTheSameAshTwice()
    {
        var capture = Capture(Fixture("ash-washout-ordered", 3, 7, false,
            [new(0, WashOutAsh: 2), new(0, WashOutAsh: 2), new(0, WashOutAsh: 1)]));
        Assert.Equal(new(0, 2, 2, 7), Receipt(capture, 0, 2));
        Assert.Equal(new(0, 2, 1, 7), Receipt(capture, 1, 2));
        Assert.Equal(new(0, 1, 0, 0), Receipt(capture, 2, 1));
        var final = WildfireTransportFieldState.Unpack(capture.FinalAtmosphericFields![0]);
        Assert.Equal(0, final.Ash);
        Assert.Equal(0, final.AshContamination);
    }

    [UnityShaderFact]
    public void ReceiptUsesEarlierTaintAndSurvivesLaterFreshAsh()
    {
        uint history = new WildfireMaterialFieldState(WildfireMaterialClass.Tree, 7, 2, 3,
            WildfireAshQuality.Fertile, WildfireContaminationBehavior.None, 6).Pack();
        var fixture = Fixture("ash-washout-taint-before-fresh-after", 2, 0, false,
            [new(0, SetAshContamination: 5), new(0, WashOutAsh: 3), new(0, SetAsh: 2)]) with
            { CompanionFields = [history, 0, 0] };
        var capture = Capture(fixture);
        Assert.Equal(fixture.CompanionFields, capture.FinalCompanionFields);
        Assert.Empty(Assert.Single(capture.Ticks).Deltas);
        Assert.Equal(new(0, 3, 2, 5), Receipt(capture, 1, 3));
        var final = WildfireTransportFieldState.Unpack(capture.FinalAtmosphericFields![0]);
        Assert.True(final.Ash > 0);
        Assert.Equal(0, final.AshContamination);
    }

    [UnityShaderFact]
    public void ActiveAshSourceCannotBeWashedOut()
    {
        var capture = Capture(Fixture("ash-washout-active-source", 3, 7, true, [new(0, WashOutAsh: 3)]));
        Assert.Equal(new(0, 3, 0, 7), Receipt(capture, 0, 3));
    }

    [UnityShaderFact]
    public void ExplicitZeroIsReceiptedAndLeavesAshForTheNextRemoval()
    {
        var capture = Capture(Fixture("ash-washout-zero", 2, 3, false, [new(0, WashOutAsh: 0), new(0, WashOutAsh: 3)]));
        Assert.Equal(new(0, 0, 0, 3), Receipt(capture, 0, 0));
        Assert.Equal(new(0, 3, 2, 3), Receipt(capture, 1, 3));
    }

    [UnityShaderFact]
    public void CollectionAndWashoutShareOneOrderedAshBudget()
    {
        var capture = Capture(Fixture("ash-washout-mixed-collectors", 3, 0, false,
            [new(0, CollectAsh: new(1)), new(0, WashOutAsh: 1), new(0, CollectAsh: new(2)), new(0, WashOutAsh: 3)]));
        uint[] words = Assert.Single(capture.Ticks).AppliedChangeWords!;
        Assert.Equal(new(0, 1, 1), FireSimGpuProtocol.DecodeCollectionReceipt(
            new(words[0], words[1], words[2], words[3]), new(0, 1)));
        Assert.Equal(new(0, 1, 1, 0), Receipt(capture, 1, 1));
        Assert.Equal(new(0, 2, 1), FireSimGpuProtocol.DecodeCollectionReceipt(
            new(words[8], words[9], words[10], words[11]), new(0, 2)));
        Assert.Equal(new(0, 3, 0, 0), Receipt(capture, 3, 3));
    }

    [UnityShaderFact]
    public void MixedCommandsAndReplayedReceiptsCannotSpendAsh()
    {
        var fixture = Fixture("ash-washout-invalid-commands", 3, 7, false,
            [new(0, WashOutAsh: 3), new(0, WashOutAsh: 3), new(0, WashOutAsh: 3), new(0, WashOutAsh: 3)]);
        uint[] words = fixture.ExternalChanges![0].Words;
        words[1] |= FireSimGpuProtocol.CollectAshMask;
        words[7] = 7; // Receipt contamination is not valid request data.
        words[10] |= FireSimGpuProtocol.CollectionReceiptValidMask;
        var capture = Capture(fixture);
        for (int i = 0; i < 3; i++)
            Assert.Throws<InvalidOperationException>(() => Receipt(capture, i, 3));
        Assert.Equal(new(0, 3, 3, 7), Receipt(capture, 3, 3));
    }

    private static FireSimAshWashoutReceipt Receipt(ShaderSnapshotCapture capture, int index, byte requested)
    {
        uint[] words = Assert.Single(capture.Ticks).AppliedChangeWords!;
        int start = index * FireSimGpuProtocol.UInt32WordsPerChange;
        return FireSimGpuProtocol.DecodeWashoutReceipt(new(words[start], words[start + 1], words[start + 2], words[start + 3]), new(0, requested));
    }

    private static ShaderSnapshotFixture Fixture(string name, byte ash, byte contamination, bool source, FireSimChange[] changes)
    {
        ushort[] cells = new ushort[Math.Max(1, changes.Length)];
        cells[0] = PackedCell.Pack(0, 0, 0, 0, 1, 0);
        uint[] transport = new uint[cells.Length];
        transport[0] = new WildfireTransportFieldState(0, 0, 0, ash, contamination, source).Pack();
        return new(1, name, 89, new(cells.Length, 1, 1), new(0, 0, cells.Length), cells,
            InitialAtmosphericFields: transport, ExternalChanges: [ShaderSnapshotExternalChanges.Encode(1, changes)]);
    }
}
