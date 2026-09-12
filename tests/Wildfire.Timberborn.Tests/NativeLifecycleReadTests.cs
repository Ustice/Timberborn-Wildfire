using System.Collections;
using System.Reflection;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeLifecycleReadTests
{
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
