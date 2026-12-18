using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;

namespace Wildfire.Timberborn.Tests;

public sealed class FireDispatchWarmupTests
{
    [Fact]
    public void OnlyClosedManagedMethodsDeclaredByWildfireAreCandidates()
    {
        using var native = new NativeManagedTestContext();
        var mod = native.LoadMod();
        var type = mod.GetType(typeof(FireDispatchWarmup).FullName!, throwOnError: true)!;
        var candidates = type.GetMethod(nameof(FireDispatchWarmup.Candidates), BindingFlags.Static | BindingFlags.NonPublic)!;
        var methods = Assert.IsAssignableFrom<IEnumerable<MethodInfo>>(candidates.Invoke(null, null)).ToArray();
        Assert.Contains(methods, method => method.DeclaringType == mod.GetType(typeof(TimberbornFireSystem).FullName!)
            && method.Name == nameof(TimberbornFireSystem.Tick));
        Assert.Contains(methods, method => method.DeclaringType == typeof(FireSimStepCoordinator));
        Assert.All(methods, method =>
        {
            Assert.True(method.Module.Assembly == mod ||
                method.Module.Assembly == typeof(FireSimStepCoordinator).Assembly);
            Assert.False(method.ContainsGenericParameters);
            Assert.False(method.IsSpecialName);
            Assert.NotNull(method.GetMethodBody());
        });
    }
}
