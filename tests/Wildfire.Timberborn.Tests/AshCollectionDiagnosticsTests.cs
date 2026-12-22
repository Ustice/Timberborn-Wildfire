using System.Collections;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed partial class NativeRuntimeIncompleteDispatchTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GathererSurveyRunsForTraceOrExplicitDiagnosticsOnly(bool resource)
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareSurvey();
        if (resource) f.DispatchResource();
        else f.Dispatch();
        Assert.Equal(TimberbornStepLog.Enabled ? 1 : 0, f.Surveys);
        Assert.Equal(TimberbornStepLog.Enabled, f.Messages.Any(message =>
            message.StartsWith("wildfire_timberborn_fertile_ash_collection_applied ")));
        Assert.Equal(1, f.ReadGathererCount());
        Assert.Equal(1, f.Surveys);

        // Removing a flag while paused changes the live survey. A traced
        // build continues to report the sample that accompanied the step.
        f.FlagsInRange = 0;
        Assert.Equal(TimberbornStepLog.Enabled ? 1 : 0, f.ReadGathererCount());
        Assert.Equal(TimberbornStepLog.Enabled ? 1 : 2, f.Surveys);
        Assert.Empty(f.Warnings);
        Assert.False(f.Poisoned);
        Assert.Equal(1u, f.LastTick);
    }

    [Fact]
    public void BoundAshAndActiveSourcesAloneDoNotTriggerAFlagScan()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareSurvey(looseAsh: false);
        f.Dispatch();
        Assert.Equal((0, 0, 0, 2, 0), f.ReadSurvey());
        Assert.Equal(0, f.Surveys);
        Assert.Empty(f.Warnings);
    }

    [Fact]
    public void OneLooseDepositCanServeTwoFlagsWithoutRecordingAPickup()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true) { FlagsInRange = 2 };
        f.PrepareSurvey();
        f.Dispatch();
        Assert.Equal((2, 1, 2, 2, 0), f.ReadSurvey());
        Assert.Empty(f.Warnings);
    }

    private sealed partial class Fixture
    {
        internal int FlagsInRange { get; set; } = 1;
        internal int Surveys { get; private set; }

        internal void PrepareSurvey(bool looseAsh = true)
        {
            var type = _runtime.GetType();
            Set(_runtime, "_releaseSettings", NativeRuntimeSettingsTests.CreateSettings(_ => 1));
            var field = type.GetField("_ashFieldService", Flags)!.GetValue(_runtime)!;
            var entries = (IDictionary)field.GetType().GetProperty("Entries")!.GetValue(field)!;
            void Add(int index, WildfireAshQuality quality, string source = "Tree", int units = 1, bool active = false) =>
                entries.Add(index, New("Ash.TimberbornAshFieldEntry", index, quality, units,
                    Enum.Parse(M("Ash.TimberbornAshSourceKind"), source), 1u, 1u, 2, 0, 0, active));

            Add(0, WildfireAshQuality.Fertile, "WorkedSoil", units: looseAsh ? 2 : 1);
            Add(1, WildfireAshQuality.Fertile, active: true);
            Add(2, WildfireAshQuality.Spent);
            Add(3, WildfireAshQuality.Tainted);

            var adapter = Proxy("Ash.ITimberbornFertileAshCollectionAdapter", (_, args) =>
            {
                Surveys++;
                Assert.Single((IEnumerable)args[1]!);
                return New("Ash.TimberbornFertileAshCollectionAdapterResult", FlagsInRange, 1, FlagsInRange, 0,
                    Array.CreateInstance(M("Ash.TimberbornFertileAshCollectedCell"), 0));
            });
            Set(_runtime, "_gathererSurvey", New("Ash.TimberbornFertileAshCollectionService", adapter,
                type.GetField("_logSink", Flags)!.GetValue(_runtime)));
        }

        internal int ReadGathererCount() => ReadSurvey().Posts;

        internal (int Posts, int Deposits, int Nearby, int Skipped, int Goods) ReadSurvey()
        {
            var snapshot = Call(_runtime, "ReadAsh", 1u)!;
            var summary = snapshot.GetType().GetProperty("Collection")!.GetValue(snapshot)!;
            int Read(string name) => (int)summary.GetType().GetProperty(name)!.GetValue(summary)!;
            return (Read("GathererPostCount"), Read("CandidateCellCount"), Read("ReachableCellCount"),
                Read("SkippedTaintedOrSpentCellCount"), (int)snapshot.GetType().GetProperty("CollectedGoods")!.GetValue(snapshot)!);
        }
    }
}
