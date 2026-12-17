using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeBuildingRangeTests
{
    [Theory]
    [InlineData(16, 0, 3, true)]
    [InlineData(17, 0, 3, false)]
    [InlineData(0, 0, 19, true)]
    [InlineData(0, 0, 20, false)]
    [InlineData(16, 0, 4, false)]
    public void CoverageUsesSixteenTileSphere(int x, int y, int z, bool expected)
    {
        using var f = new Fixture();
        var actual = f.Coverage.GetMethod("Contains", Static)!.Invoke(null, [f.Vector(.5f, 3, .5f), f.Grid(x, y, z), 16]);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("FireBell.FireBellConfigurator", "FireBell.WildfireFireBellSpec", "FireBell", "FireBell.FireBellRange")]
    [InlineData("Automation.SensorConfigurator", "Automation.WildfireHeatSensorSpec", "HeatSensor", "Automation.SensorRange")]
    [InlineData("Automation.SensorConfigurator", "Automation.WildfireAirQualitySensorSpec", "AirQualitySensor", "Automation.SensorRange")]
    public void NativeRangeModuleFindsExactlyOneRangeAndAddsItsOwnPlacementPreview(
        string configurator, string spec, string building, string rangeType)
    {
        using var f = new Fixture();
        var providerType = f.Mod.GetType($"Wildfire.Timberborn.{configurator}+Module")!;
        object[] dependencies = building == "FireBell"
            ? [Activator.CreateInstance(f.Mod.GetType("Wildfire.Timberborn.FireBell.FireBellReturnsInitializer")!, new object?[1])!]
            : [];
        var provider = Activator.CreateInstance(providerType, Instance, null, dependencies, null)!;
        var nativeUi = RuntimeHelpers.GetUninitializedObject(f.T("Timberborn.RangedEffectBuildingUI", "RangedEffectBuildingUIConfigurator"));
        var modules = Array.CreateInstance(f.T("Timberborn.TemplateInstantiation", "TemplateModule"), 2);
        modules.SetValue(providerType.GetMethod("Get")!.Invoke(provider, null), 0);
        modules.SetValue(nativeUi.GetType().GetMethod("ProvideTemplateModule", Static)!.Invoke(null, null), 1);
        var factory = Activator.CreateInstance(f.T("Timberborn.TemplateInstantiation", "TemplateInstantiatorProvider"), null, null, modules)!;
        var instantiator = factory.GetType().GetMethod("Get")!.Invoke(factory, null)!;
        var specs = Array.CreateInstance(f.T("Timberborn.BlueprintSystem", "ComponentSpec"), 1);
        specs.SetValue(Activator.CreateInstance(f.Mod.GetType($"Wildfire.Timberborn.{spec}")!), 0);
        var blueprintType = f.T("Timberborn.BlueprintSystem", "Blueprint");
        var children = typeof(System.Collections.Immutable.ImmutableArray<>).MakeGenericType(blueprintType).GetField("Empty")!.GetValue(null)!;
        var blueprint = Activator.CreateInstance(blueprintType, $"Wildfire.{building}.Folktails", specs, children)!;
        object?[] args = [blueprint, null, null];
        instantiator.GetType().GetMethod("GetInstanceComponents", Instance)!.Invoke(instantiator, args);
        var types = ((IEnumerable)args[2]!).Cast<Type>().ToArray();
        var contract = f.T("Timberborn.BuildingRange", "IBuildingWithRange");
        Assert.Single(types, contract.IsAssignableFrom);
        Assert.Contains(f.Mod.GetType($"Wildfire.Timberborn.{rangeType}")!, types);
        Assert.Single(types, t => t == f.T("Timberborn.RangedEffectBuildingUI", "BuildingWithRangePreviewUpdater"));
    }

    [Fact]
    public void FireBellUsesSharedSurfaceCoverageWithoutObjectHighlights()
    {
        using var f = new Fixture();
        var range = Activator.CreateInstance(f.Range, new object?[] { null, null, null })!;
        Assert.Empty(((IEnumerable)f.Range.GetMethod("GetObjectsInRange")!.Invoke(range, null)!).Cast<object>());
        Assert.Equal("Wildfire.FireBell.Response", f.Range.GetProperty("RangeName")!.GetValue(range));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly NativeManagedTestContext _native = new();
        internal readonly Assembly Mod;
        internal readonly Type Range;
        internal Type Coverage => Mod.GetType("Wildfire.Timberborn.FireResponse.FireResponseCoverage")!;
        internal Fixture() { Mod = _native.LoadMod(); Range = Mod.GetType("Wildfire.Timberborn.FireBell.FireBellRange")!; }
        internal Type T(string assembly, string name) => _native.LoadNative(assembly).GetType(assembly + "." + name)!;
        internal object Vector(float x, float y, float z) => Activator.CreateInstance(_native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3")!, x, y, z)!;
        internal object Grid(int x, int y, int z) => Activator.CreateInstance(_native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int")!, x, y, z)!;
        public void Dispose() => _native.Dispose();
    }
    private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
}
