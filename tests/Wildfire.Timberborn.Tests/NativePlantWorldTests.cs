using System.Reflection;
using System.Text.Json.Nodes;
using static Wildfire.Timberborn.Tests.NativePartialYieldFixture;

namespace Wildfire.Timberborn.Tests;

// Drive the installed world.json stream reader and writer across fresh managed
// contexts. A pine owns two named yielders. The native zero belongs to resin.
public sealed class NativePlantWorldTests
{
    private const string Remainder = "Wildfire.PlantRemainderV1:Cuttable";
    private const string Seed = """
        {"GameVersion":"1.1.2.9-2ca4f6e-xsm","Singletons":{},"Entities":[{
          "Id":"fc42b692-36a8-42c3-aed8-5c08d4796496","Template":"Pine","Components":{
            "LivingNaturalResource":{"IsDead":true},
            "Yielder:Gatherable":{"Yield":{"Good":"PineResin","Amount":0}}
          }}]}
        """;
    private static JsonNode Components(JsonNode world) => world["Entities"]![0]!["Components"]!;

    [Fact]
    public void StandingLogSurvivesTwoWorldWritesAndDepletionLeavesOnlyNativeZero()
    {
        string saved;
        using (var first = new Pine(Seed))
        {
            int events = 0;
            first.Native.YielderType.GetEvent("YieldDecreased")!.AddEventHandler(first.Wood, (EventHandler)((_, _) => events++));
            Assert.Equal(2, first.Logs);
            first.BurnOne();
            Assert.Equal(0, events);
            Assert.Equal(1, first.Logs);
            Assert.Equal(0, first.Resin);
            saved = first.Save();
            var state = Components(JsonNode.Parse(saved)!);
            if (first.Native.HasPersistenceFlag)
            {
                Assert.Null(state["Yielder:Cuttable"]);
                Assert.Equal(1, state[Remainder]!["Amount"]!.GetValue<int>());
            }
        }
        using (var second = new Pine(saved))
        {
            Assert.Equal(1, second.Logs);
            Assert.Equal(2, second.Native.InitialQuantity(second.Wood));
            Assert.Equal(0, second.Resin);
            saved = second.Save();
        }
        using (var third = new Pine(saved))
        {
            Assert.Equal(1, third.Logs);
            third.TakeRemaining();
            Assert.Equal(0, third.Logs);
            saved = third.Save();
            var state = Components(JsonNode.Parse(saved)!);
            Assert.Null(state[Remainder]);
            Assert.Equal(0, state["Yielder:Cuttable"]!["Yield"]!["Amount"]!.GetValue<int>());
        }
        using var stump = new Pine(saved);
        Assert.Equal(0, stump.Logs);
        Assert.Equal(0, stump.Resin);
    }

    [Fact]
    public void FullTreeStaysImplicitWithNativeOptOut()
    {
        using var pine = new Pine(Seed);
        var state = Components(JsonNode.Parse(pine.Save())!);
        Assert.Null(state[Remainder]);
        if (pine.Native.HasPersistenceFlag) Assert.Null(state["Yielder:Cuttable"]);
        Assert.Equal(0, state["Yielder:Gatherable"]!["Yield"]!["Amount"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("Good", "PineResin")]
    [InlineData("Capacity", 3)]
    [InlineData("Amount", 2)]
    [InlineData("Amount", 0)]
    [InlineData("Amount", -1)]
    [InlineData("native", 0)]
    public void InvalidOrConflictingRemainderCannotReplenishWood(string key, object value)
    {
        var world = JsonNode.Parse(Seed)!;
        var components = Components(world);
        components[Remainder] = new JsonObject { ["Good"] = "Log", ["Capacity"] = 2, ["Amount"] = 1 };
        if (key == "native")
            components["Yielder:Cuttable"] = JsonNode.Parse("""{"Yield":{"Good":"Log","Amount":0}}""");
        else components[Remainder]![key] = JsonValue.Create(value);
        using var pine = new Pine(world.ToJsonString(), restore: false);
        var error = Assert.Throws<TargetInvocationException>(() => pine.Restore());
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal(key == "native" ? 0 : 2, pine.Logs);
    }

    private sealed class Pine : IDisposable
    {
        public readonly NativePartialYieldFixture Native = new();
        private readonly NativeEntityWorld _world;
        private readonly object _sap;
        public readonly object Wood;
        public int Logs => Native.RawQuantity(Wood);
        public int Resin => Native.RawQuantity(_sap);

        public Pine(string json, bool restore = true)
        {
            _world = Native.CreateWorld();
            Native.LastNativeLoader = _world.Loader(json);
            Wood = Load("Cuttable", "Log");
            _sap = Load("Gatherable", "PineResin");
            if (restore) Restore();
        }

        public void Restore()
        {
            Native.Restore(_sap);
            Native.Restore(Wood);
        }

        private object Load(string name, string good)
        {
            var yielder = Native.NewYielder(name, good, 2);
            Set(yielder, "_goodAmountSerializer", Native.AmountSerializer(good));
            Call(yielder, "Load", Native.LastNativeLoader);
            return yielder;
        }

        public void BurnOne()
        {
            var result = Native.Helper.GetMethod("Apply", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [Wood, "Cuttable", "Log", 1])!;
            Assert.Equal("Applied", Native.Status(result));
        }

        public void TakeRemaining() => Call(Wood, "DecreaseYield", Native.YielderType.GetProperty("Yield")!.GetValue(Wood)!);

        public string Save()
        {
            var empty = JsonNode.Parse(Seed)!;
            Components(empty).AsObject().Remove("Yielder:Gatherable");
            return _world.Save(empty.ToJsonString(), saver =>
            {
                foreach (var yielder in new[] { Wood, _sap })
                {
                    Call(yielder, "Save", saver);
                    Call(Native.Correction(yielder), "Save", saver);
                }
            });
        }

        private static object Call(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method)!.Invoke(target, args)!;
        public void Dispose() => Native.Dispose();
    }
}
