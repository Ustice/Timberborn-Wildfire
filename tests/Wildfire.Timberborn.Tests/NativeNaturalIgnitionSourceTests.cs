using System.Reflection;
using System.Collections;
using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeNaturalIgnitionSourceTests
{
    [Theory]
    [InlineData(4, "DeadVegetation", 16f)]
    [InlineData(16, "DeadVegetation", 0f)]
    [InlineData(16, "FireUsingBuilding", 0f)]
    [InlineData(17, "DeadVegetation", float.NaN)]
    [InlineData(17, "FireUsingBuilding", 0f)]
    public void IgnitionReadsOnlyTheSoilTouchingTheSource(int height, string kind, float expected)
    {
        var native = NativeManagedTestContext.ProxyContracts;
        var ignition = native.LoadMod().GetType("Wildfire.Timberborn.Ignition.TimberbornNaturalIgnition")!;
        var read = ignition.GetMethod("ReadFuel", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var indices = RuntimeHelpers.GetUninitializedObject(NativeSoilFixture.T("MapIndexSystem.MapIndexService"));
        NativeSoilFixture.Set(indices, "<Stride>k__BackingField", 7); // width 5, padded on both sides
        var grid = new FireGrid(5, 3, 18);
        int anchor = grid.ToIndex(3, 2, height);
        int first = grid.ToIndex(1, 1, height);
        int spent = grid.ToIndex(0, 1, height);
        var footprint = new IgnitionFootprint(Guid.NewGuid(), height, [anchor, spent, first]);
        ushort[] cells = new ushort[grid.CellCount];
        cells[anchor] = cells[first] = PackedCell.Pack(4, 0, 1, 0, 1, 0);
        cells[spent] = PackedCell.SetFuel(cells[first], 0);
        int reads = 0;
        var columns = NativePersistenceProxy.Create(NativeSoilFixture.T("TerrainSystem.IThreadSafeColumnTerrainMap"), (method, args) =>
        {
            Assert.Equal("TryGetIndexAtCeiling", method.Name);
            Assert.Equal(16, args[0]); // (1,1) in native padded coordinates, not the anchor or spent corner
            Assert.Equal(height, args[1]);
            args[2] = height == 4 ? 16 : 51;
            reads++;
            return height is 4 or 16;
        });
        var moisture = NativePersistenceProxy.Create(NativeSoilFixture.T("SoilMoistureSystem.ISoilMoistureService"), (method, args) =>
        {
            Assert.Equal("SoilMoisture", method.Name);
            Assert.NotEqual(17, height);
            return args[0] switch { 16 => 16f, 51 => 0f, _ => throw new InvalidOperationException() };
        });
        var observer = Activator.CreateInstance(ignition, null, null, moisture, indices, columns, null, null, null);
        var source = Enum.Parse<NaturalIgnitionKind>(kind);
        object? Observe() => read.Invoke(observer, [footprint, grid, cells, source]);
        Assert.Equal((first, expected), Observe());
        Array.Clear(cells);
        Assert.Null(Observe());
        Assert.Equal(1, reads);
    }

    [Fact]
    public void OrdinaryBuildKeepsTheOriginalIgnitionClockForAllPresets()
    {
        using var native = new NativeManagedTestContext();
        var clock = native.LoadMod().GetType("Wildfire.Timberborn.Runtime.NativeFireClock")!;
        var hazardTick = clock.GetMethod("HazardTick", BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (uint interval in new uint[] { 8, 480 })
            foreach (uint step in new uint[] { 1, 8, 160, 479, 480, uint.MaxValue })
                Assert.Equal(step, hazardTick.Invoke(null, [step, interval]));
    }

    [Theory]
    [InlineData("Grill.Folktails", true)]
    [InlineData("Bakery.Folktails", true)]
    [InlineData("Smelter.Folktails", true)]
    [InlineData("Smelter.IronTeeth", true)]
    [InlineData("Lodge.Folktails", false)]
    [InlineData("Warehouse.Folktails", false)]
    [InlineData("FireBell.Folktails", false)]
    [InlineData("WorkshopNamedGrill.Folktails", false)]
    [InlineData("Grill.ModdedFaction", false)]
    public void OnlyVerifiedFuelUsingTemplatesEnterBuildingRegistry(string name, bool expected)
    {
        using var native = new NativeManagedTestContext();
        var type = native.LoadMod().GetType("Wildfire.Timberborn.Ignition.NaturalIgnitionSource")!;
        Assert.Equal(expected, type.GetMethod("IsFireUsingTemplate", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [name]));
    }
    [Theory]
    [InlineData("Grill.Folktails", 1)]
    [InlineData("Lodge.Folktails", 0)]
    public void NativeRegistrationUsesTemplateIdentityWithoutReadingDisplayName(string templateName, int expected)
    {
        using var native = new NativeManagedTestContext();
        Type T(string assembly, string name) => native.LoadNative(assembly).GetType(assembly + "." + name)!;
        object Blank(string assembly, string name) => RuntimeHelpers.GetUninitializedObject(T(assembly, name));
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var mod = native.LoadMod();
        var registry = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ignition.NaturalIgnitionRegistry")!)!;
        var source = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ignition.NaturalIgnitionSource")!, registry)!;
        var block = Blank("Timberborn.BlockSystem", "BlockObject");
        var state = Blank("Timberborn.BlockSystem", "BlockObjectState");
        var stateField = state.GetType().GetField("_state", flags)!;
        stateField.SetValue(state, Enum.Parse(stateField.FieldType, "Finished"));
        block.GetType().GetField("_blockObjectState", flags)!.SetValue(block, state);
        var template = Activator.CreateInstance(T("Timberborn.TemplateSystem", "TemplateSpec"))!;
        template.GetType().GetProperty("TemplateName")!.SetValue(template, templateName);
        var entity = Blank("Timberborn.EntitySystem", "EntityComponent");
        entity.GetType().GetField("<EntityId>k__BackingField", flags)!.SetValue(entity,
            Guid.Parse("fc4a96ac-4f21-4d1a-818a-fdf0959545f2"));
        var values = new List<object> { block, template, entity };
        var cache = Blank("Timberborn.BaseComponentSystem", "ComponentCache");
        var map = Activator.CreateInstance(T("Timberborn.BaseComponentSystem", "TypeIndexMap"))!;
        var indices = (IDictionary)map.GetType().GetField("_typeIndex", flags)!.GetValue(map)!;
        for (int i = 0; i < values.Count; i++) indices.Add(values[i].GetType(), i);
        foreach (var type in new[] { T("Timberborn.NaturalResourcesLifecycle", "LivingNaturalResource"),
            T("Timberborn.Workshops", "Manufactory"), T("Timberborn.WorkSystem", "Workplace") }) indices.Add(type, null);
        cache.GetType().GetField("_components", flags)!.SetValue(cache, values);
        cache.GetType().GetField("_typeIndexMap", flags)!.SetValue(cache, map);
        T("Timberborn.BaseComponentSystem", "BaseComponent").GetField("_componentCache", flags)!.SetValue(source, cache);
        source.GetType().GetMethod("PostInitializeEntity")!.Invoke(source, null);
        Assert.Equal(expected, registry.GetType().GetProperty("Count", flags)!.GetValue(registry));
        source.GetType().GetMethod("DeleteEntity")!.Invoke(source, null);
        Assert.Equal(0, registry.GetType().GetProperty("Count", flags)!.GetValue(registry));
    }

}
