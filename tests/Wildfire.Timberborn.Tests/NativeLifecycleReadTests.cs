using System.Collections;
using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Consequences;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeLifecycleReadTests
{
    [Theory]
    [InlineData("unchanged")]
    [InlineData("growth")]
    [InlineData("death")]
    [InlineData("exclusion")]
    [InlineData("tree-evidence")]
    [InlineData("crop-evidence")]
    [InlineData("empty-remnant")]
    [InlineData("harvest-stock")]
    [InlineData("inventory-declaration")]
    [InlineData("identity")]
    [InlineData("presence")]
    public void FinalLifecycleReadPreservesEveryStateAndHistoricalIdentityCheck(string change)
    {
        var id = Guid.NewGuid(); var retired = Guid.NewGuid(); var grid = new FireGrid(1, 1, 1);
        var body = new TimberbornInitialMaterialBody(id, "Pine", TimberbornInitialBodyShape.Tree,
            [new(new(0, 0, 0), 0)], [], [], null);
        TimberbornRetainedBodyObservation State(bool changed) => new(
            changed && change == "identity" ? retired : id,
            changed && change == "exclusion" ? TimberbornInitialCaptureExclusion.TreeLeftover : null,
            changed && change == "death",
            !(changed && change == "tree-evidence"),
            changed && change == "inventory-declaration" ? [new(TimberbornNativeInventoryRole.GoodStack, "GoodStack")] : [],
            changed && change == "growth" ? 0.75f : 0.5f,
            changed && change == "crop-evidence",
            changed && change == "empty-remnant",
            changed && change == "harvest-stock");
        var world = new TimberbornInitialWorldCapture(grid, [body], [], [], new(grid, [], [], []));
        var observed = new TimberbornOwnedLifecycleObservation(new(world, [body], [State(false)]),
            [new(id, TimberbornOwnedBodyPresence.Live), new(retired, TimberbornOwnedBodyPresence.Absent)]);
        int bodiesRead = 0, identitiesRead = 0;
        void Verify() => observed.RequireLifecycleUnchanged(current =>
        {
            Assert.Same(body, current); bodiesRead++; return State(true);
        }, identity =>
        {
            identitiesRead++;
            return identity == id || change == "presence" ? TimberbornOwnedBodyPresence.Live : TimberbornOwnedBodyPresence.Absent;
        });
        if (change == "unchanged")
        {
            Verify(); Assert.Equal(1, bodiesRead); Assert.Equal(2, identitiesRead);
        }
        else Assert.Throws<InvalidOperationException>(Verify);
    }

    [Theory]
    [InlineData("unchanged")]
    [InlineData("water")]
    [InlineData("soil")]
    [InlineData("parallel-tick")]
    [InlineData("membership")]
    public void NativeFinalReadChecksTheCapturedWorldAfterStaging(string change)
    {
        var environment = new NativeEnvironmentFixture();
        var native = NativeEnvironmentFixture.Context;
        var registry = Activator.CreateInstance(native.LoadNative("Timberborn.EntitySystem").GetType("Timberborn.EntitySystem.EntityRegistry")!)!;
        var mod = native.LoadMod();
        var guard = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Resources.NativeResourceCoordinator")!)!;
        var provider = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider")!,
            registry, environment.NativeProvider, guard)!;
        var capture = provider.GetType().GetMethod("ReadLifecycleDuringScope", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Func<object> scope = () =>
        {
            var read = capture.Invoke(provider, [new FireGrid(1, 1, 6), Array.Empty<Guid>()])!;
            switch (change)
            {
                case "water": environment.SetWaterDepth(13, 2); break;
                case "soil": environment.Moisture[13] = 9; break;
                case "parallel-tick": environment.TickFinished = false; break;
                case "membership": ((IList)registry.GetType().GetField("_entitiesInInstantiationOrder", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(registry)!).Add(null); break;
            }
            var validate = (Action)read.GetType().GetProperty("ValidateUnchanged")!.GetValue(read)!;
            if (change == "unchanged") validate();
            else Assert.Throws<InvalidOperationException>(validate);
            return read;
        };
        guard.GetType().GetMethod("CaptureAtRest")!.MakeGenericMethod(typeof(object)).Invoke(guard, [scope]);
        guard.GetType().GetMethod("ThrowIfSaveUnsafe")!.Invoke(guard, null);
    }
}
