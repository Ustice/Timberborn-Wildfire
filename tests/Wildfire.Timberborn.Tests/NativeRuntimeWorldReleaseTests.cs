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
        f.CheckWorldRelease(unload);
    }

    private sealed partial class Fixture
    {
        internal void CheckWorldRelease(bool unload)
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

            if (unload) Call(_runtime, "Unload");
            else Call(_runtime, "ClearPreparedWorldState");

            Assert.Equal(unload ? null : "original scorch", GetField(_runtime, "_savedScorch"));
            Assert.Equal(unload ? (int?)null : 42, GetField(_runtime, "_savedFirePhase"));
            Assert.Equal(-1L, GetField(_runtime, "_fireObservedRevision"));
            foreach (string name in new[] { "_fireObservedSystem", "_fireObservation", "_observedCellsReader",
                         "_observedTransportReader", "_ashGrowthField", "_ashGrowthObservation", "_onGround" })
                Assert.Null(GetField(_runtime, name));
        }
    }
}
