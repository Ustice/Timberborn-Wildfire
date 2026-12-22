using System.Collections;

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

    private sealed partial class Fixture
    {
        internal int FlagsInRange { get; set; } = 1;
        internal int Surveys { get; private set; }

        internal void PrepareSurvey()
        {
            var type = _runtime.GetType();
            Set(_runtime, "_releaseSettings", NativeRuntimeSettingsTests.CreateSettings(_ => 1));
            var field = type.GetField("_ashFieldService", Flags)!.GetValue(_runtime)!;
            var entries = (IDictionary)field.GetType().GetProperty("Entries")!.GetValue(field)!;
            var entry = New("Ash.TimberbornAshFieldEntry", 0, Wildfire.Core.WildfireAshQuality.Fertile, 1,
                Enum.Parse(M("Ash.TimberbornAshSourceKind"), "Tree"), 1u, 1u, 2, 0, 0, false);
            entries.Add(0, entry);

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

        internal int ReadGathererCount()
        {
            var snapshot = Call(_runtime, "ReadAsh", 1u)!;
            var summary = snapshot.GetType().GetProperty("Collection")!.GetValue(snapshot)!;
            return (int)summary.GetType().GetProperty("GathererPostCount")!.GetValue(summary)!;
        }
    }
}
