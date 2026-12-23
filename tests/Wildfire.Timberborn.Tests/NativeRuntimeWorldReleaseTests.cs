using System.Runtime.CompilerServices;
using Wildfire.Core;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

public sealed partial class NativeRuntimeIncompleteDispatchTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RuntimeReleasesObservedFieldsButKeepsTheSaveForFailedPreparation(bool unload)
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareWorldRelease();
        f.CheckWorldRelease(unload);
    }

    [Fact]
    public void RejectedWorldAttachmentCannotPublishEitherReaderOrReplaceTheDispatchTarget()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.CheckRejectedAttachment();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void WorldUnloadFinishesCleanupAndPreservesFailures(bool failLog, bool failSimulator)
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareWorldRelease();
        f.CheckFaultedUnload(failLog, failSimulator);
    }

    [Fact]
    public void WorldUnloadCannotDetachASystemDuringInventoryTransfer()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareWorldRelease();
        f.CheckRejectedUnload();
    }

    [Fact]
    public void FailedPreparationReleasesEveryResourceAndKeepsOriginalSaveEvenWhenCleanupFails()
    {
        var f = new Fixture(synchronizationAlreadyComplete: true);
        f.PrepareWorldRelease();
        f.CheckFaultedRollback();
    }

    private sealed partial class Fixture
    {
        internal void CheckRejectedAttachment()
        {
            // The candidate supplies the actual simulator interfaces. No GPU operation
            // can run here. The transaction must reject attachment before publication.
            var candidate = RuntimeHelpers.GetUninitializedObject(M("Simulation.TimberbornComputeFireSimulator"));
            Set(candidate, "<Grid>k__BackingField", new FireGrid(1, 1, 1));
            var system = New("Runtime.TimberbornFireSystem", candidate);
            var dispatcher = New("Runtime.TimberbornFixedCadenceFireDispatcher", system);
            var original = GetField(_runtime, "_dispatcher");
            Transfer(() =>
            {
                var failure = InnerFailure(() => Call(_runtime, "PublishPreparedSystem", system, dispatcher, null, null, null));
                Assert.IsType<InvalidOperationException>(failure);
            });
            Assert.Same(Simulator, GetField(_resources, "_simulator"));
            Assert.Same(_system, GetField(_runtime, "_fireSystem"));
            Assert.Same(original, GetField(_runtime, "_dispatcher"));
            Assert.Null(GetField(_runtime, "_observedCellsReader"));
            Assert.Null(GetField(_runtime, "_observedTransportReader"));
            Dispatch();
            Assert.Equal(1, Simulator.Swaps);
        }

        internal void CheckRejectedUnload()
        {
            Transfer(() => Assert.IsType<InvalidOperationException>(InnerFailure(Unload)));
            Assert.Equal("Ready", State);
            Assert.Same(Simulator, GetField(_resources, "_simulator"));
            Assert.Same(_system, GetField(_runtime, "_fireSystem"));
            Assert.NotNull(GetField(_runtime, "_ashGrowthObservation"));
            Assert.Equal("original scorch", GetField(_runtime, "_savedScorch"));
            Assert.DoesNotContain(Messages, message => message.Contains("adapter_stopping"));
            Dispatch();
            Assert.Equal(1, Simulator.Swaps);
            Unload();
            AssertReleased(true);
        }

        private string State => _runtime.GetType().GetProperty("InitializationState")!.GetValue(_runtime)!.ToString()!;
        private void Unload() => Call(_runtime, "Unload");

        internal void CheckFaultedUnload(bool failLog, bool failSimulator)
        {
            var logError = new IOException("stopping");
            var simulatorError = new IOException("disposing");
            int disposals = 0;
            Simulator.OnDispose = () =>
            {
                disposals++;
                if (failSimulator) throw simulatorError;
            };
            Set(_runtime, "_logSink", Proxy("Runtime.ITimberbornFireLogSink", (_, args) =>
            {
                var message = (string)args[0]!;
                Messages.Add(message);
                if (failLog && message.Contains("adapter_stopping")) throw logError;
                return null;
            }));

            var error = InnerFailure(Unload);
            Assert.Equal(1, disposals);
            Assert.Equal("Unloaded", State);
            Assert.Null(GetField(_resources, "_simulator"));
            Assert.Null(GetField(_runtime, "_dispatcher"));
            Assert.Null(GetField(_runtime, "_fireSystem"));
            Assert.Null(GetField(_system, "_fireSimulator"));
            Assert.Null(_system.GetType().GetProperty("HostDispatch", Flags)!.GetValue(_system));
            AssertReleased(true);
            Assert.DoesNotContain(Messages, message => message.Contains("runtime_unloaded"));
            if (failLog && failSimulator)
                Assert.Equal(new Exception[] { logError, simulatorError }, Assert.IsType<AggregateException>(error).InnerExceptions);
            else
                Assert.Same(failLog ? logError : simulatorError, error);

            failLog = false;
            Unload();
            Call(_system, "Dispose");
            Assert.Equal(1, disposals);
        }

        internal void CheckFaultedRollback()
        {
            var preparation = new IOException("restoring");
            var disposal = new IOException("disposing");
            bool detached = false;
            Action[] releases = [() => throw disposal, () => detached = true];
            var error = InnerFailure(() => Call(_runtime, "CleanupFailedPreparation", preparation, releases));
            Assert.Equal(new Exception[] { preparation, disposal }, Assert.IsType<AggregateException>(error).InnerExceptions);
            Assert.True(detached);
            AssertReleased(false);
        }

        internal void PrepareWorldRelease()
        {
            // Supply the remaining world services used by Unload on the native dispatch fixture.
            foreach (string name in new[] { "_vacatedTreeCells", "_changedNativeEntities", "_ashSites",
                         "_nativeBoundaryUpdates", "_persistence" })
            {
                var field = _runtime.GetType().GetField(name, Flags)!;
                field.SetValue(_runtime, Activator.CreateInstance(field.FieldType, nonPublic: true));
            }
            Set(_runtime, "_playerFireAlertCameraFocus", New("Alerts.TimberbornPlayerFireAlertCameraFocus", null, null, null));
            var initialization = New("Runtime.TimberbornRuntimeInitialization");
            Set(_runtime, "<Initialization>k__BackingField", initialization);
            Call(initialization, "Load");
            Call(initialization, "Update", (Func<FireGrid>)(() => new(1, 1, 1)), (Func<bool>)(() => true), (Action<FireGrid>)(_ => { }));
            var missing = M("Settings.WildfireReleaseSettingReadResult").GetMethod("Missing")!.Invoke(null, null);
            var store = Proxy("Settings.IWildfireReleaseSettingsStore", (m, _) => m.Name == "get_SourceName" ? "release" : missing);
            Set(_runtime, "_releaseSettings", New("Settings.WildfireReleaseSettings", store));
            Set(_runtime, "_observedCellsReader", Proxy("Simulation.ITimberbornCellFieldReader", (_, _) => new ushort[1]));
            Set(_runtime, "_observedTransportReader", Proxy("Simulation.ITimberbornTransportFieldReader", (_, _) =>
                new[] { new WildfireTransportFieldState(0, 0, 0, 3, 0, false).Pack() }));
            Set(_runtime, "_onGround", (Func<int, bool>)(_ => true));
            Set(_runtime, "_savedScorch", "original scorch");
            Set(_runtime, "_savedFirePhase", 42);
            var observation = _resources.GetType().GetMethod("CaptureAtRest")!.MakeGenericMethod(typeof(object))
                .Invoke(_resources, [(Func<object?>)(() => Call(_runtime, "ReadAshGrowthObservation"))]);
            Assert.NotNull(observation);
            Assert.Same(observation, GetField(_runtime, "_ashGrowthObservation"));
        }

        internal void CheckWorldRelease(bool unload)
        {
            if (unload) Unload();
            else Call(_runtime, "CleanupFailedPreparation", new IOException("preparing"), Array.Empty<Action>());

            AssertReleased(unload);
        }

        private void AssertReleased(bool unload)
        {
            Assert.Equal(unload ? null : "original scorch", GetField(_runtime, "_savedScorch"));
            Assert.Equal(unload ? (int?)null : 42, GetField(_runtime, "_savedFirePhase"));
            Assert.Equal(-1L, GetField(_runtime, "_fireObservedRevision"));
            foreach (string name in new[] { "_fireObservedSystem", "_fireObservation", "_observedCellsReader",
                         "_observedTransportReader", "_ashGrowthField", "_ashGrowthObservation", "_onGround" })
                Assert.Null(GetField(_runtime, name));
        }
    }
}
