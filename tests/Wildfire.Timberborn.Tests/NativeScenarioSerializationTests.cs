using System.Reflection;
using System.Text;

namespace Wildfire.Timberborn.Tests;

// Actual installed serializers over small archive-shaped values. No game load or fluid simulation.
public sealed class NativeScenarioSerializationTests
{
    [Theory]
    [InlineData("0.690307:0:0:3:0.6909341", 3, 0.6909341f)]
    [InlineData("0.6341752:0:0:1", 1, 0.6341752f)]
    [InlineData("0.3:0.1:0", 0, 0.3f)]
    public void WaterColumnsRetainFloorAndSeparatePreviousDepth(string token, byte floor, float previousDepth)
    {
        using var fixture = new Serializer("WaterColumnPackedListSerializer");
        object column = fixture.Read(token);
        Assert.Equal(floor, Field<byte>(column, "Floor"));
        Assert.Equal(previousDepth, Field<float>(column, "OldWaterDepth"));
        string encoded = fixture.Write(column);
        Assert.Equal(5, encoded.Split(':').Length);
        object restored = fixture.Read(encoded);
        foreach (string field in new[] { "WaterDepth", "Contamination", "Overflow", "OldWaterDepth" })
            Assert.Equal(Field<float>(column, field), Field<float>(restored, field));
        Assert.Equal(floor, Field<byte>(restored, "Floor"));
    }

    [Fact]
    public void EmptyOutflowUsesMinusOneButAnActualIndexZeroRemainsAReference()
    {
        using var fixture = new Serializer("ColumnOutflowsPackedListSerializer");
        object empty = fixture.Read("0");
        Assert.Equal(-1, Field<int>(Field<object>(empty, "BottomFlow"), "Index3D"));
        Assert.Equal("0", fixture.Write(empty));
        const string token = "0|0.25:0:871|0.3096481:0";
        object value = fixture.Read(token);
        Assert.Equal(0, Field<int>(Field<object>(value, "BottomFlow"), "Index3D"));
        Assert.Equal(871, Field<int>(Field<object>(value, "TopFlow"), "Index3D"));
        Assert.Equal(token, fixture.Write(value));
    }

    [Fact]
    public void ExtraOutflowsRoundTripAfterTheFourDirectionalSlots()
    {
        using var fixture = new Serializer("ColumnOutflowsPackedListSerializer");
        const string token = "12|0.125:0:0:0:123|0.5:456|0.25";
        Assert.Equal(token, fixture.Write(fixture.Read(token)));
    }

    [Fact]
    public void NativeWriterDiscardsExtraOnlyOutflowsWithoutAnyDirectionalTarget()
    {
        using var fixture = new Serializer("ColumnOutflowsPackedListSerializer");
        Assert.Equal("0", fixture.Write(fixture.Read("0:0:0:0:123|0.5")));
    }

    private static T Field<T>(object value, string name) =>
        (T)value.GetType().GetField(name)!.GetValue(value)!;

    private sealed class Serializer : IDisposable
    {
        private readonly NativeManagedTestContext _native = new();
        private readonly object _instance;
        private readonly MethodInfo _read;
        private readonly MethodInfo _write;

        public Serializer(string name)
        {
            Type type = _native.LoadNative("Timberborn.WaterSystem").GetType("Timberborn.WaterSystem." + name)!;
            _instance = Activator.CreateInstance(type)!;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            _read = type.GetMethod("Deserialize", flags)!;
            _write = type.GetMethod("Serialize", flags)!;
        }

        public object Read(string token) => _read.Invoke(_instance, new object[] { token })!;
        public string Write(object value)
        {
            var text = new StringBuilder();
            _write.Invoke(_instance, new[] { value, text });
            return text.ToString();
        }
        public void Dispose() => _native.Dispose();
    }
}
