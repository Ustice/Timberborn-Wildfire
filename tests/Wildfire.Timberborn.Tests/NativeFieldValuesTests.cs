using Wildfire.Timberborn.Mapping;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeFieldValuesTests
{
    [Fact]
    public void ReorderingClearsOldReadingsIncludingContamination()
    {
        var values = new NativeFieldValues<float>(9);
        values.Replace(1, 1, 0.25f, true);
        values.Replace(1, 0, 0, false);
        Assert.Equal(0f, values.Level(1));
        Assert.Equal(0f, values.Extra(1));
    }

    [Fact]
    public void IndependentRefreshesKeepSignedZerosTraceAmountsAndDryContamination()
    {
        var first = new NativeFieldValues<float>(257);
        var next = new NativeFieldValues<float>(first);
        next.Record(256, 0, float.Epsilon, true);
        next.Record(120, -0f, -0f, true);
        next.Record(97, float.Epsilon, 0, false);
        var clean = new NativeFieldValues<float>(next);
        clean.Record(256, 1, 0, false);
        var dry = new NativeFieldValues<float>(clean);
        var returned = new NativeFieldValues<float>(dry);
        returned.Record(64, 0, 1, true);

        Assert.Equal(0f, first.Extra(256));
        Assert.Equal(float.Epsilon, next.Extra(256));
        Assert.Equal(0f, next.Level(256));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(next.Level(120)));
        Assert.Equal(int.MinValue, BitConverter.SingleToInt32Bits(next.Extra(120)));
        Assert.Equal(float.Epsilon, next.Level(97));
        Assert.Equal(1f, clean.Level(256));
        Assert.Equal(0f, clean.Extra(256));
        Assert.Equal(dry.Length, dry.NextStored(0));
        Assert.Equal(0f, dry.Extra(64));
        Assert.Equal(1f, returned.Extra(64));
        Assert.Equal(returned.Length, returned.NextStored(0));
    }
}
