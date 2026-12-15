using Wildfire.Core;
using Wildfire.Unity;
using static Wildfire.Shader.Tests.UnityShaderHarness;

namespace Wildfire.Shader.Tests;

public sealed class TerrainCoolingShaderTests
{
    [UnityShaderFact]
    public void LowHeatLeftAcrossAirAndUnlitFuelStopsProducingSmoke()
    {
        // Uniform residual heat survives averaging and keeps emitting fresh
        // smoke even when no fuel has burned for many steps.
        const int width = 9;
        ushort air = PackedCell.Pack(0, 2, 0, 0, 0, 0);
        var cells = Enumerable.Repeat(air, width * width).ToArray();
        int center = cells.Length / 2;
        cells[center] = PackedCell.Pack(8, 2, 1, 0, 1, 0);
        var fixture = new ShaderSnapshotFixture(1, "cold-smoke-plateau", 107,
            new ComputeGridDimensions(width, width, 1), new ShaderSnapshotLayer(0, 0, cells.Length), cells);

        var capture = Capture(fixture, tickCount: 12);
        Assert.Equal(8, PackedCell.Fuel(capture.FinalPackedCells[center]));
        Assert.All(capture.FinalPackedCells, cell => Assert.Equal(0, PackedCell.Heat(cell)));
        Assert.NotNull(capture.FinalAtmosphericFields);
        Assert.All(capture.FinalAtmosphericFields, word => Assert.Equal(0u, word));
    }

    [UnityShaderFact]
    public void BuriedRockCoolsAfterTheLastHeatSourceDisappears()
    {
        // One buried cell sees no air. The next sees only a cold cell two layers
        // above it. Rounding an average can preserve their last heat indefinitely.
        var rock = FireSimBaselineDefinition.SolidTerrain;
        var cells = new ushort[] { PackedCell.Pack(0, 5, 0, 0, 1, 0), PackedCell.Pack(0, 1, 0, 0, 1, 0),
            (ushort)rock.PackedMaterial, 0 };
        var fixture = new ShaderSnapshotFixture(1, "buried-rock-cooling", 107,
            new ComputeGridDimensions(1, 1, 4), new ShaderSnapshotLayer(0, 0, 1), cells,
            CompanionFields: [rock.CompanionMaterial, rock.CompanionMaterial, rock.CompanionMaterial, 0]);
        var capture = Capture(fixture, tickCount: 6);
        Assert.Equal(new ushort[] { 4096, 4096, 4096, 0 }, capture.FinalPackedCells);
        Assert.NotNull(capture.FinalAtmosphericFields);
        Assert.All(capture.FinalAtmosphericFields, word => Assert.Equal(0u, word));
    }
}
