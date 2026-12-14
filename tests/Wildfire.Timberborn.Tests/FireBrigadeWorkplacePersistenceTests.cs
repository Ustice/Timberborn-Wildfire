using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class FireBrigadeWorkplacePersistenceTests
{
    private static readonly NativeManagedTestContext Native = NativeManagedTestContext.ProxyContracts;

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void NativePersistenceRetainsConsentOnlyForSupportedWorkplaces(bool supported, bool savedConsent, bool expected)
    {
        var type = Native.LoadMod().GetType("Wildfire.Timberborn.FireBell.FireBrigadeWorkplace")!;
        var source = Activator.CreateInstance(type, new object?[1])!;
        Set(type, source, "Volunteers", savedConsent);
        var values = new Dictionary<object, object?>();
        var persistence = Native.LoadNative("Timberborn.Persistence");
        var world = Native.LoadNative("Timberborn.WorldPersistence");
        var objectSaver = NativePersistenceProxy.Create(persistence.GetType("Timberborn.Persistence.IObjectSaver")!, (method, args) =>
        {
            Assert.Equal("Set", method.Name);
            values[args[0]!] = args[1];
            return null;
        });
        var saver = NativePersistenceProxy.Create(world.GetType("Timberborn.WorldPersistence.IEntitySaver")!, (_, _) => objectSaver);
        type.GetMethod("Save")!.Invoke(source, [saver]);
        var objectLoader = NativePersistenceProxy.Create(persistence.GetType("Timberborn.Persistence.IObjectLoader")!, (method, args) =>
        {
            Assert.Equal("Get", method.Name);
            return values[args[0]!];
        });
        var loader = NativePersistenceProxy.Create(world.GetType("Timberborn.WorldPersistence.IEntityLoader")!, (method, args) =>
        {
            Assert.Equal("TryGetComponent", method.Name);
            args[1] = objectLoader;
            return true;
        });
        var restored = Activator.CreateInstance(type, new object?[1])!;
        Set(type, restored, "Supported", supported);
        type.GetMethod("Load")!.Invoke(restored, [loader]);
        Assert.Equal(expected, type.GetProperty("Volunteers")!.GetValue(restored));
    }

    [Fact]
    public void ExistingNativeSaveWithoutConsentProtectsTheWorkplace()
    {
        var type = Native.LoadMod().GetType("Wildfire.Timberborn.FireBell.FireBrigadeWorkplace")!;
        var workplace = Activator.CreateInstance(type, new object?[1])!;
        Set(type, workplace, "Supported", true);
        var loaderType = Native.LoadNative("Timberborn.WorldPersistence").GetType("Timberborn.WorldPersistence.IEntityLoader")!;
        var loader = NativePersistenceProxy.Create(loaderType, (method, _) =>
        {
            Assert.Equal("TryGetComponent", method.Name);
            return false;
        });
        type.GetMethod("Load")!.Invoke(workplace, [loader]);
        Assert.Equal(false, type.GetProperty("Volunteers")!.GetValue(workplace));
    }

    private static void Set(Type type, object target, string property, bool value) =>
        type.GetField($"<{property}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
}
