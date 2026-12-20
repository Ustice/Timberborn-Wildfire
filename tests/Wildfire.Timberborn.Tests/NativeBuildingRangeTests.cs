using System.Collections;
using System.Reflection;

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
    [InlineData("Fan.FanConfigurator", "Fan.WildfireSmokeFanSpec", "SmokeFan", "Fan.FanRange")]
    [InlineData("Mist.MistConfigurator", "Mist.WildfireMistTowerSpec", "MistTower", "Mist.MistRange")]
    public void NativeRangeModuleFindsExactlyOneRangeAndAddsItsOwnPlacementPreview(
        string configurator, string spec, string building, string rangeType)
    {
        using var f = new Fixture();
        var providerType = f.Mod.GetType($"Wildfire.Timberborn.{configurator}+Module")!;
        string? initializer = building switch
        {
            "FireBell" => "FireBell.FireBellReturnsInitializer",
            "MistTower" => "Mist.MistTankInitializer",
            _ => null
        };
        object[] dependencies = initializer == null ? [] :
            [Activator.CreateInstance(f.Mod.GetType($"Wildfire.Timberborn.{initializer}")!, new object?[1])!];
        var provider = Activator.CreateInstance(providerType, Instance, null, dependencies, null)!;
        string faction = building == "SmokeFan" ? "IronTeeth" : "Folktails";
        var types = f.Components($"{building}.{faction}", f.Mod.GetType($"Wildfire.Timberborn.{spec}")!,
            providerType.GetMethod("Get")!.Invoke(provider, null)!, f.NativeModule("RangedEffectBuildingUI"));
        var contract = f.T("Timberborn.BuildingRange", "IBuildingWithRange");
        var range = Assert.Single(types, contract.IsAssignableFrom);
        Assert.Equal(f.Mod.GetType($"Wildfire.Timberborn.{rangeType}"), range);
        Assert.Single(types, t => t == f.T("Timberborn.RangedEffectBuildingUI", "BuildingWithRangePreviewUpdater"));
        if (building is "SmokeFan" or "MistTower")
        {
            Assert.True(f.T("Timberborn.BlockSystem", "IPreviewValidator").IsAssignableFrom(range));
            Assert.False(f.T("Timberborn.BlockSystem", "IBlockObjectValidator").IsAssignableFrom(range));
        }
        if (building == "SmokeFan")
        {
            var marker = Assert.Single(types, t => t == f.Mod.GetType("Wildfire.Timberborn.Fan.FanOutletMarker"));
            Assert.True(f.T("Timberborn.BlockSystem", "IPreviewSelectionListener").IsAssignableFrom(marker));
            Assert.True(f.T("Timberborn.SelectionSystem", "ISelectionListener").IsAssignableFrom(marker));
        }
    }

    [Theory]
    [InlineData("SmokeFan.IronTeeth", "MechanicalSystem", "MechanicalBuildingSpec")]
    [InlineData("MistTower.Folktails", "WorkSystem", "WorkplaceSpec")]
    public void StandardBuildingComponentsProvideNativeAutomationInput(string building, string system, string spec)
    {
        using var f = new Fixture();
        var types = f.Components(building, f.T("Timberborn." + system, spec), f.NativeModule(system),
            f.NativeModule("AutomationBuildings"), f.NativeModule("Automation"));
        Assert.Single(types, t => t == f.T("Timberborn.AutomationBuildings", "PausableBuildingTerminal"));
        Assert.Single(types, t => t == f.T("Timberborn.Automation", "Automatable"));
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
        internal object NativeModule(string system) =>
            T("Timberborn." + system, system + "Configurator").GetMethod("ProvideTemplateModule", Static)!.Invoke(null, null)!;

        internal Type[] Components(string building, Type spec, params object[] providers)
        {
            using var data = FireResponseBlueprint.Open(building);
            var template = data.RootElement.GetProperty("TemplateSpec").GetProperty("TemplateName").GetString();
            Assert.Equal("Wildfire." + building, template);
            Assert.True(data.RootElement.TryGetProperty(spec.Name, out _));
            var modules = Array.CreateInstance(T("Timberborn.TemplateInstantiation", "TemplateModule"), providers.Length);
            for (int i = 0; i < providers.Length; i++) modules.SetValue(providers[i], i);
            var factory = Activator.CreateInstance(T("Timberborn.TemplateInstantiation", "TemplateInstantiatorProvider"), null, null, modules)!;
            var instantiator = factory.GetType().GetMethod("Get")!.Invoke(factory, null)!;
            var specs = Array.CreateInstance(T("Timberborn.BlueprintSystem", "ComponentSpec"), 1);
            specs.SetValue(Activator.CreateInstance(spec), 0);
            var blueprintType = T("Timberborn.BlueprintSystem", "Blueprint");
            var children = typeof(System.Collections.Immutable.ImmutableArray<>).MakeGenericType(blueprintType).GetField("Empty")!.GetValue(null)!;
            var blueprint = Activator.CreateInstance(blueprintType, template, specs, children)!;
            object?[] args = [blueprint, null, null];
            instantiator.GetType().GetMethod("GetInstanceComponents", Instance)!.Invoke(instantiator, args);
            return ((IEnumerable)args[2]!).Cast<Type>().ToArray();
        }

        internal object Vector(float x, float y, float z) => Activator.CreateInstance(_native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3")!, x, y, z)!;
        internal object Grid(int x, int y, int z) => Activator.CreateInstance(_native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int")!, x, y, z)!;
        public void Dispose() => _native.Dispose();
    }
    private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
}
