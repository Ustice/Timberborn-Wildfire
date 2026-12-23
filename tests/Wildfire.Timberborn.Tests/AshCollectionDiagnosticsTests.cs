using System.Collections;
using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed partial class NativeRuntimeIncompleteDispatchTests
{
    [Fact]
    public void RuntimeWithoutDiagnosticsNeverConsultsFlags()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareAsh();
        f.Dispatch();
        Assert.Empty(f.Warnings);
        Assert.DoesNotContain(f.Messages, message => message.Contains("fertile_ash_collection"));
        Assert.Equal(1u, f.LastTick);
    }

    [Fact]
    public void SurveyAndWarningFailuresCannotPoisonACommittedFireStep()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true) { FailSurvey = true, FailWarnings = true };
        f.PrepareSurvey();
        f.Dispatch();
        Assert.Equal(0, f.ReadGathererCount());
        Assert.Equal(1, f.Surveys);
        Assert.StartsWith("wildfire_timberborn_fertile_ash_apply_failed tick=1", Assert.Single(f.Warnings));
        Assert.False(f.Poisoned);
        Assert.Equal(1, f.PositionReads);
    }

    [Fact]
    public void UnloadingCommandsDropsTheSurveyAndDetachesItsTrace()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareSurvey();
        f.UnloadCommands();
        f.DispatchResource();
        Assert.False(f.HasSurvey);
        Assert.Empty(f.Warnings);
        Assert.Equal(0, f.Surveys);
        Assert.Equal(1, f.PositionReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GathererSurveyRunsForTraceOrExplicitDiagnosticsOnly(bool resource)
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareSurvey();
        int scansBeforeExposure = -1;
        f.OnPositions = () => scansBeforeExposure = f.Surveys;
        if (resource) f.DispatchResource();
        else f.Dispatch();
        Assert.Equal(TimberbornStepLog.Enabled ? 1 : 0, scansBeforeExposure);
        Assert.Equal(scansBeforeExposure, f.Surveys);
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
        internal bool FailSurvey { get; init; }
        internal bool HasSurvey => _diagnostics.GetType().GetField("_gathererSurvey", Flags)!.GetValue(_diagnostics) is not null;
        internal void UnloadCommands() => Call(_commands, "Unload");

        internal int FlagsInRange { get; set; } = 1;
        internal int Surveys { get; private set; }

        internal void PrepareAsh(bool looseAsh = true)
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
        }

        internal void PrepareSurvey(bool looseAsh = true)
        {
            PrepareAsh(looseAsh);
            var selection = RuntimeHelpers.GetUninitializedObject(_native.LoadNative("Timberborn.SelectionSystem")
                .GetType("Timberborn.SelectionSystem.EntitySelectionService")!);
            _commands = New("Qa.TimberbornQaRuntimeCommands", _runtime, selection, null, null, null, null, null);
            _diagnostics = _commands.GetType().GetField("_diagnostics", Flags)!.GetValue(_commands)!;
            Set(_diagnostics, "_logSink", _runtime.GetType().GetField("_logSink", Flags)!.GetValue(_runtime));
            Call(_commands, "Load");
            SetSurvey(deposits =>
            {
                Surveys++;
                if (FailSurvey) throw new InvalidOperationException("Flag unavailable");
                Assert.Single(deposits);
                return (FlagsInRange, FlagsInRange);
            });
        }

        private object _commands = null!;
        private object _diagnostics = null!;

        private void SetSurvey(Func<IEnumerable, (int Total, int Nearby)> countFlags) =>
            Set(_diagnostics, "_gathererSurvey", New("Qa.GathererRangeSurvey", countFlags));

        internal int ReadGathererCount() => ReadSurvey().Posts;

        internal (int Posts, int Deposits, int Nearby, int Skipped, int Goods) ReadSurvey()
        {
            var snapshot = Call(_runtime, "ReadAsh", 1u)!;
            var summary = Call(_diagnostics, "ReadGatherers", 1u)!;
            int Read(string name) => (int)summary.GetType().GetProperty(name)!.GetValue(summary)!;
            return (Read("Flags"), Read("Deposits"), Read("FlagsNearAsh"),
                Read("SkippedTaintedOrSpent"), (int)snapshot.GetType().GetProperty("CollectedGoods")!.GetValue(snapshot)!);
        }
    }
}
