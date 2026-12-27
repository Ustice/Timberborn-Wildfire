using System.Collections;
using System.Reflection;
using Wildfire.Timberborn.Qa;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeQaConfigurationTests
{
    [Fact]
    public void GameBindsOneCommandHostWithItsSettlementAndVolunteerServices()
    {
        using var native = new NativeManagedTestContext();
        var mod = native.LoadMod();
        var bindito = native.LoadNative("Bindito.Core");
        object Create(string type, params object?[] args) =>
            Activator.CreateInstance(bindito.GetType("Bindito.Core.Internal." + type, true)!, args)!;

        // Use the installed binding builders, without instantiating any Unity objects.
        var binder = Create("Binder", (object?)null);
        var builders = Create("BindingBuilderRegistry", binder);
        var definition = Create("ContainerDefinition", builders, null, null);
        var install = definition.GetType().GetMethod("Install")!;
        var inContext = definition.GetType().GetMethod("HasContext", BindingFlags.Static | BindingFlags.NonPublic)!;
        var configurator = bindito.GetType("Bindito.Core.IConfigurator", true)!;
        foreach (var type in mod.GetTypes().Where(t => !t.IsAbstract && configurator.IsAssignableFrom(t)))
            if ((bool)inContext.Invoke(null, [type, "Game"])!)
                install.Invoke(definition, [Activator.CreateInstance(type)]);
        builders.GetType().GetMethod("BuildAllBindings")!.Invoke(builders, null);
        var bindings = (IDictionary)binder.GetType().GetProperty("Bindings")!.GetValue(binder)!;

        void Singleton(string contract, string? implementation = null)
        {
            var key = mod.GetType("Wildfire.Timberborn." + contract, true)!;
            var binding = bindings[key];
            Assert.NotNull(binding);
            Assert.Equal("Singleton", binding.GetType().GetProperty("Scope")!.GetValue(binding)!.ToString());
            var provision = binding.GetType().GetProperty("ProvisionBinding")!.GetValue(binding)!;
            Assert.Equal("Wildfire.Timberborn." + (implementation ?? contract),
                ((Type)provision.GetType().GetProperty("Type")!.GetValue(provision)!).FullName);
        }
        Singleton("Qa.TimberbornQaSession");
        Singleton("Qa.TimberbornQaRuntimeCommands");
        Singleton("Qa.TimberbornQaCommandHost");
        Singleton("Qa.TimberbornQaCommandFileBridge");
        Singleton("Qa.ITimberbornQaSoilMoistureMapProbe", "Qa.TimberbornQaSoilMoistureMapProbe");
        Singleton("Qa.ITimberbornQaCommandLogSink", "Qa.UnityTimberbornQaCommandLogSink");
        Singleton("Qa.ITimberbornQaBorrowedDuty", "FireBell.BorrowedDutyQaApi");
        Singleton("FireBell.BorrowedDutyFixture");
        bool development = TimberbornQaCommandPolicy.BuildDefault == TimberbornQaCommandAccess.Development;
        foreach (string name in new[] { "Qa.TimberbornOwnedImportDiagnostics", "Qa.TimberbornNativeWaterTaintDiagnostics" })
        {
            if (development) Singleton(name);
            else Assert.Null(mod.GetType("Wildfire.Timberborn." + name));
        }
    }
}
