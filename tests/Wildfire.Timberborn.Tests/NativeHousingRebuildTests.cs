using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Wildfire.Timberborn.FireSafety;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeHousingRebuildTests
{
    [Fact]
    public void BothFactionsCanReplacePaidHomesButNotBreedingPods()
    {
        using var native = new NativeManagedTestContext();
        using var archive = ZipFile.OpenRead(Path.Combine(native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
        var homes = new List<string>();
        foreach (var entry in archive.Entries.Where(e => e.FullName.StartsWith("Buildings/Housing/", StringComparison.Ordinal)
            && e.Name.EndsWith(".blueprint.json", StringComparison.Ordinal)))
        {
            using var stream = entry.Open();
            using var json = JsonDocument.Parse(stream);
            var blueprint = json.RootElement;
            string name = blueprint.GetProperty("TemplateSpec").GetProperty("TemplateName").GetString()!;
            if (!name.EndsWith(".Folktails", StringComparison.Ordinal) && !name.EndsWith(".IronTeeth", StringComparison.Ordinal))
                continue;

            bool home = blueprint.TryGetProperty("DwellingSpec", out var dwelling);
            Assert.Equal(home ? RebuildKind.Housing : RebuildKind.Unsupported, RebuildTemplates.Classify(name));
            if (!home) continue;
            homes.Add(name);
            Assert.True(blueprint.TryGetProperty("EnterableSpec", out _));
            Assert.True(dwelling.GetProperty("MaxBeavers").GetInt32() > 0);
            Assert.NotEmpty(blueprint.GetProperty("BuildingSpec").GetProperty("BuildingCost").EnumerateArray());
        }
        Assert.Contains("Lodge.Folktails", homes);
        Assert.Contains("Barrack.IronTeeth", homes);
        Assert.Contains("Rowhouse.IronTeeth", homes);
        Assert.Equal(RebuildKind.Unsupported, RebuildTemplates.Classify("Lodge.OtherFaction"));
    }

    [Theory]
    [InlineData("_adults")]
    [InlineData("_children")]
    [InlineData("_enterersInside")]
    public void HousingWaitsForBothUnassignmentAndPhysicalExit(string occupants)
    {
        using var native = new NativeManagedTestContext();
        var house = Activator.CreateInstance(native.LoadNative("Timberborn.DwellingSystem")
            .GetType("Timberborn.DwellingSystem.Dwelling", true)!)!;
        var entrance = Activator.CreateInstance(native.LoadNative("Timberborn.EnterableSystem")
            .GetType("Timberborn.EnterableSystem.Enterable", true)!)!;
        var policy = native.LoadMod().GetType(typeof(TimberbornOwnedStructureRebuildApi).FullName!, true)!;
        var check = policy.GetMethod("RequireVacant", BindingFlags.Static | BindingFlags.NonPublic)!;
        void Prepare() => check.Invoke(null, [house, entrance]);

        // Drive the game's actual count properties without creating a Unity scene.
        Prepare();
        object component = occupants == "_enterersInside" ? entrance : house;
        var members = component.GetType().GetField(occupants, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(component)!;
        var member = RuntimeHelpers.GetUninitializedObject(members.GetType().GetGenericArguments()[0]);
        members.GetType().GetMethod("Add")!.Invoke(members, [member]);
        if (occupants == "_enterersInside")
        {
            using var water = new NativeShorelineWaterFixture(native);
            var blocker = policy.GetMethod("StorageBlocker", BindingFlags.NonPublic | BindingFlags.Static)!;
            Assert.Equal("Inside", blocker.Invoke(null, [water.Bucket(), entrance]));
            var workshop = policy.GetMethod("WorkshopBlocker", BindingFlags.NonPublic | BindingFlags.Static)!;
            Assert.Equal("Inside", workshop.Invoke(null, [water.Bucket(), entrance]));
        }
        var refusal = Assert.Throws<TargetInvocationException>(Prepare).InnerException!;
        Assert.Equal("Wildfire.Recovery.Occupied", refusal.GetType()
            .GetProperty("LocalizationKey", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(refusal));
        members.GetType().GetMethod("Clear")!.Invoke(members, null);
        Prepare();
    }
}
