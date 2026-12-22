using System.Collections;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshSoilMappingTests
{
    [Fact]
    public void NativeCeilingsKeepTheStrongestSourcePerColumnAndIgnoreEmptySpace()
    {
        var f = new Fixture();
        var sources = f.Capture((1, 1), (1, 3), (3, 2), (2, 3), (0, 3)).ToArray();
        Assert.Equal(2, sources.Length);
        Assert.Equal(.9f, sources.Single(source => source.Column == 4).Strength, 6);
        Assert.Equal(.6f, sources.Single(source => source.Column == 13).Strength, 6);
        Assert.Equal(.9f, Assert.Single(f.Capture((1, 3), (1, 1))).Strength, 6);
        Assert.Equal(.3f, Assert.Single(f.Capture((1, 1))).Strength, 6);
    }

    [Fact]
    public void FreshSnapshotTracksNativeColumnRelocationAndBarrierChanges()
    {
        var f = new Fixture();
        var old = f.Capture((3, 3));
        Assert.Equal(13, old.Single().Column);
        f.Soil.Counts[4] = 1; f.Soil.SetColumn(4, 2, 3);
        Assert.Equal(4, f.Capture((3, 3)).Single().Column);
        Assert.Equal(13, old.Single().Column); // Already captured worker data is immutable.
        f.Barriers[4 + 3 * 9] = true;
        Assert.Empty(f.Capture((3, 3)));
        f.Barriers[4 + 3 * 9] = false;
        Assert.Equal(4, f.Capture((3, 3)).Single().Column);
        f.Soil.Counts[4] = 0;
        Assert.Empty(f.Capture((3, 3)));
    }

    private sealed class Fixture
    {
        internal readonly NativeAshGrowthSoilFixture Soil;
        internal readonly bool[] Barriers = new bool[36];
        private readonly object _map, _barriers;
        internal Fixture()
        {
            Soil = new(new NativeAshGrowthFixture());
            _map = Activator.CreateInstance(Mod("Ash.TimberbornAshSoilSourceMap"), Flags, null,
                [Soil.Indices, Soil.Columns, .9f], null)!;
            _barriers = View(Barriers);
        }

        internal IEnumerable<(int Column, float Strength)> Capture(params (int Cell, int Strength)[] deposits)
        {
            var result = (IEnumerable)Call(_map, "Capture", new FireGrid(1, 1, 4), SoilDeposits(deposits), _barriers);
            // Read the actual worker array on each assertion so a later capture cannot silently overwrite it.
            return result.Cast<object>().Select(source => ((int)Get(source, "Column"), (float)Get(source, "Strength")));
        }
    }
}
