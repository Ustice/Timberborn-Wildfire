using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeWindProviderTests
{
    [Fact]
    public void ReadsLiveNativeWeatherInGridSpaceWithoutCachingTheFirstObservation()
    {
        using var native = new NativeManagedTestContext();
        var serviceType = native.LoadNative("Timberborn.WindSystem").GetType("Timberborn.WindSystem.WindService", true)!;
        var service = RuntimeHelpers.GetUninitializedObject(serviceType);
        var providerType = native.LoadMod().GetType("Wildfire.Timberborn.Runtime.TimberbornWindProvider", true)!;
        var provider = Activator.CreateInstance(providerType, service)!;
        var wind = providerType.GetProperty("CurrentWind")!;
        var direction = serviceType.GetProperty("WindDirection")!;
        var strength = serviceType.GetProperty("WindStrength")!;

        // Supply a weather change through the installed game's properties in this fixture only.
        FireSimWind Observe(float x, float y, float value)
        {
            direction.SetValue(service, Activator.CreateInstance(direction.PropertyType, x, y));
            strength.SetValue(service, value);
            return (FireSimWind)wind.GetValue(provider)!;
        }

        Assert.Equal(new FireSimWind(1, 0, .5f), Observe(1, 0, .5f));
        Assert.Equal(new FireSimWind(0, -1, .75f), Observe(0, 1, .75f));
        Assert.Equal(new FireSimWind(-.6f, .8f, 1), Observe(-3, -4, 1.2f));
        Assert.Equal(FireSimWind.None, Observe(1, 0, 0));
    }
}
