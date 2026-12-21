using System.Collections;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class MistRangeTests
{
    [Fact]
    public void OutlineMatchesSprayAcrossAMixedStreetAndCutawayDoesNotDisableSpray()
    {
        var point = Native.LoadNative("UnityEngine.CoreModule").GetType("UnityEngine.Vector3Int")!;
        object At(int x, int height = 4) => Activator.CreateInstance(point, x, 0, height)!;
        int ceiling = 4;
        bool flooded = true;
        var levels = Proxy("LevelVisibilitySystem.ILevelVisibilityService", m =>
            m.Name == "get_MaxVisibleLevel" ? ceiling : throw new InvalidOperationException(m.Name));
        var terrain = NativePersistenceProxy.Create(T("TerrainSystem.ITerrainService"), (m, args) =>
        {
            int x = (int)Get(args[0]!, "x");
            int z = (int)Get(args[0]!, "z");
            return m.Name switch
            {
                "Contains" => x >= 0,
                "OnGround" => z == 4 && x != 1, // Elevated walkway over a ditch.
                "Underground" => z == 5 && x == 2, // Low overhang.
                _ => throw new InvalidOperationException(m.Name)
            };
        });
        var water = NativePersistenceProxy.Create(T("WaterSystem.IThreadSafeWaterMap"), (m, args) =>
            m.Name == "CellIsUnderwater" ? flooded && At(3).Equals(args[0]) : throw new InvalidOperationException(m.Name));
        var range = Activator.CreateInstance(Mod("Mist.MistRange"), terrain, water, levels, null, null, null)!;
        object[] Outline() => ((IEnumerable)Call(range, "VisibleStrip", At(-1), At(1, 0))).Cast<object>().ToArray();

        Assert.Equal([At(0), At(4)], Outline());
        flooded = false;
        Assert.Equal([At(0), At(3), At(4)], Outline());
        ceiling = 3;
        Assert.Empty(Outline());
        Assert.True((bool)Call(range, "CanSpray", At(3)));
        Assert.True((bool)Call(range, "HasGround", At(-1), At(1, 0)));
        Assert.False((bool)Call(range, "HasGround", At(0, 6), At(1, 0)));
    }
}
