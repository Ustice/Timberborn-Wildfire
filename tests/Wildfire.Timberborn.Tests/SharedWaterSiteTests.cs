using Wildfire.Core;
using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class SharedWaterSiteTests
{
    [Fact]
    public void SharedSitesStillDistinguishMovingWaterAndWaterQualityAtEveryLevel()
    {
        var grid = new FireGrid(3, 1, 6);
        var template = new TimberbornInitialEnvironmentCapture(grid, [], new List<TimberbornSurfaceSoilSample>(),
            [new(0, 0, 0, 2, 0, 0, 0), new(0, 0, 3, 6, 0, 0, 0), new(2, 0, 0, 6, 0, 0, 0)]);
        TimberbornInitialEnvironmentCapture Fill(TimberbornInitialEnvironmentCapture prior, float lower, float upper,
            float last = 0, float taint = 0)
        {
            var current = prior.RefreshFields(new List<TimberbornSurfaceSoilSample>(), new List<TimberbornWaterColumnSample>
            {
                new(0, 0, 0, 2, lower, 0, 0), new(0, 0, 3, 6, upper, taint, 0), new(2, 0, 0, 6, last, 0, 0)
            });
            Assert.True(prior.SharesWaterGeometry(current));
            Assert.True(prior.SharesSoilGeometry(current));
            return current;
        }
        var wet = Fill(template, 1, float.Epsilon);
        Assert.True(wet.SameMaterialBaseline(Fill(wet, .5f, 1)));
        Assert.False(wet.SameMaterialBaseline(Fill(wet, 1, 1, taint: float.Epsilon)));
        Assert.False(wet.SameMaterialBaseline(Fill(wet, 1, 1.001f)));
        Assert.False(wet.SameMaterialBaseline(Fill(wet, 1, 0, 1)));
        Assert.False(wet.SameMaterialBaseline(Fill(wet, 1, 1, float.Epsilon)));
        Assert.False(wet.SameMaterialBaseline(Fill(wet, 0, 1)));
        var full = Fill(wet, 2, 1);
        Assert.True(full.SameMaterialBaseline(Fill(full, 3, 1)));
    }

    [Fact]
    public void AChangedLayerOnSoilStillUsesTheFullMaterialComparison()
    {
        var soil = new List<TimberbornSurfaceSoilSample> { new(1, 0, 0, false, false) };
        var dry = new TimberbornInitialEnvironmentCapture(new(1, 1, 4), [0], soil,
            [new(0, 0, 1, 4, 0, 0, 0)]);
        var wet = dry.RefreshFields(soil, new List<TimberbornWaterColumnSample> { new(0, 0, 1, 4, .5f, 1, 0) });
        Assert.True(dry.SharesSoilGeometry(wet));
        Assert.True(dry.SharesWaterGeometry(wet));
        Assert.True(dry.SameMaterialBaseline(wet));
        Assert.False(dry.SameReadings(wet));
        var deep = wet.RefreshFields(soil, new List<TimberbornWaterColumnSample> { new(0, 0, 1, 4, 1.1f, 1, 0) });
        Assert.False(wet.SameMaterialBaseline(deep));
    }
}
