using System.Collections;
using System.Reflection;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeAshSoilMappingTests
{
    [Fact]
    public void NativeCeilingsSeparateStackedSourcesAndIgnoreCleanAshAndEmptySpace()
    {
        var f = new Fixture();
        var sources = f.Capture((1, 1, true), (1, 3, true), (3, 2, true), (2, 3, true), (0, 3, true));
        Assert.Equal(2, sources.Length);
        Assert.Equal(.9f, sources.Single(source => source.Column == 4).Strength, 6);
        Assert.Equal(.6f, sources.Single(source => source.Column == 13).Strength, 6);
        Assert.Empty(f.Capture((1, 3, false), (3, 0, true)));
    }

    [Fact]
    public void FreshSnapshotTracksNativeColumnRelocationAndBarrierChanges()
    {
        var f = new Fixture();
        var old = f.Capture((3, 3, true));
        Assert.Equal(13, old.Single().Column);
        f.Soil.Counts[4] = 1; f.Soil.SetColumn(4, 2, 3);
        Assert.Equal(4, f.Capture((3, 3, true)).Single().Column);
        Assert.Equal(13, old.Single().Column); // Already captured worker data is immutable.
        f.Barriers[4 + 3 * 9] = true;
        Assert.Empty(f.Capture((3, 3, true)));
        f.Barriers[4 + 3 * 9] = false;
        Assert.Equal(4, f.Capture((3, 3, true)).Single().Column);
        f.Soil.Counts[4] = 0;
        Assert.Empty(f.Capture((3, 3, true)));
    }

    private sealed class Fixture
    {
        private readonly NativeAshGrowthFixture _f = new();
        internal readonly NativeAshGrowthSoilFixture Soil;
        internal readonly bool[] Barriers = new bool[36];
        private readonly object _map, _barriers;
        private readonly Type _entry, _sourceKind;
        internal Fixture()
        {
            Soil = new(_f);
            var mod = _f.Native.LoadMod();
            _map = Activator.CreateInstance(mod.GetType("Wildfire.Timberborn.Ash.TimberbornAshSoilSourceMap")!,
                NativeAshGrowthFixture.Flags, null, [Soil.Indices, Soil.Columns, .9f], null)!;
            _entry = mod.GetType("Wildfire.Timberborn.Ash.TimberbornAshFieldEntry")!;
            _sourceKind = mod.GetType("Wildfire.Timberborn.Ash.TimberbornAshSourceKind")!;
            _barriers = Activator.CreateInstance(_f.T("Timberborn.Common", "ReadOnlyArray`1").MakeGenericType(typeof(bool)), Barriers)!;
        }
        internal (int Column, float Strength)[] Capture(params (int Cell, int Strength, bool Tainted)[] requests)
        {
            var entries = Array.CreateInstance(_entry, requests.Length);
            for (int i = 0; i < requests.Length; i++)
            {
                var request = requests[i];
                entries.SetValue(Activator.CreateInstance(_entry, request.Cell,
                    request.Tainted ? WildfireAshQuality.Tainted : WildfireAshQuality.Fertile,
                    request.Strength, Enum.ToObject(_sourceKind, 0), 1u, 1u, 2, 0, 0, false), i);
            }
            var result = (IEnumerable)_f.Call(_map, "Capture", new FireGrid(1, 1, 4), entries, _barriers)!;
            return result.Cast<object>().Select(source => ((int)_f.Get(source, "Column")!, (float)_f.Get(source, "Strength")!)).ToArray();
        }
    }
}
