using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeEngineRebuildTests
{
    [Theory]
    [InlineData("GeothermalEngine.Folktails")]
    [InlineData("GeothermalEngine.IronTeeth")]
    public void RebuildOnlyCoversPaidEnginesOnTheNativeField(string name)
    {
        using var native = new NativeManagedTestContext();
        using var archive = ZipFile.OpenRead(Path.Combine(native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
        using var stream = archive.Entries.Single(e => e.FullName.EndsWith($"/{name}.blueprint.json", StringComparison.Ordinal)).Open();
        using var json = JsonDocument.Parse(stream);
        var spec = json.RootElement;
        Assert.True(TimberbornOwnedStructureRebuildApi.IsGeothermal(name));
        Assert.False(TimberbornOwnedStructureRebuildApi.IsPowerShaft(name));
        Assert.True(TimberbornOwnedStructureRebuildApi.Supports(name));
        Assert.False(TimberbornOwnedStructureRebuildApi.Supports("GeothermalField"));
        Assert.False(TimberbornOwnedStructureRebuildApi.Supports("GeothermalEngine.Custom"));
        Assert.Equal("GeothermalField", Assert.Single(spec.GetProperty("UnderstructureConstraintSpec")
            .GetProperty("UnderstructureTemplateNames").EnumerateArray()).GetString());
        var size = spec.GetProperty("BlockObjectSpec").GetProperty("Size");
        Assert.Equal(3, size.GetProperty("X").GetInt32());
        Assert.Equal(3, size.GetProperty("Y").GetInt32());
        Assert.NotEmpty(spec.GetProperty("BuildingSpec").GetProperty("BuildingCost").EnumerateArray());
        Assert.True(spec.GetProperty("MechanicalNodeSpec").GetProperty("PowerOutput").GetInt32() > 0);
        Assert.False(spec.TryGetProperty("WorkplaceSpec", out _));
    }

    [Fact]
    public void ReplacementProtectsBothEndsOfAWireButAllowsUnusedSockets()
    {
        using var native = new NativeManagedTestContext();
        var assembly = native.LoadNative("Timberborn.Automation");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Create(string type, params object?[] args) => Activator.CreateInstance(
            assembly.GetType("Timberborn.Automation." + type, true)!, flags, null, args, null)!;
        var method = native.LoadMod().GetType(typeof(TimberbornOwnedStructureRebuildApi).FullName!, true)!
            .GetMethod("HasWiring", BindingFlags.Static | BindingFlags.NonPublic)!;
        bool Wired(object? node) => (bool)method.Invoke(null, [node])!;
        var receiver = Create("Automator", [null]);
        var source = Create("Automator", [null]);
        var socket = Create("AutomatorConnection", receiver, null);
        IList Ports(object node, string name) => (IList)node.GetType().GetField(name, flags)!.GetValue(node)!;
        Ports(receiver, "_inputConnections").Add(socket);
        Assert.False(Wired(null));
        Assert.False(Wired(receiver));
        socket.GetType().GetProperty("Transmitter")!.SetValue(socket, source);
        var outputs = Ports(source, "_outputConnections");
        outputs.Add(socket);
        Assert.True(Wired(receiver));
        Assert.True(Wired(source));
        outputs.Clear();
        socket.GetType().GetProperty("Transmitter")!.SetValue(socket, null);
        Assert.False(Wired(receiver));
        Assert.False(Wired(source));
    }
}
