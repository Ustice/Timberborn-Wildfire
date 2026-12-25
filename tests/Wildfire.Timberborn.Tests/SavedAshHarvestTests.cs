using System.Text.Json;
using System.Text.Json.Nodes;

namespace Wildfire.Timberborn.Tests;

public sealed class SavedAshHarvestTests
{
    // The original flag was demolished. The worker may have found a
    // warehouse, or be waiting with the same unit and no destination.
    private static JsonNode Returning() => JsonNode.Parse("""
        {
          "Wildfire.AshHarvestExecutor": {"Phase":4,"Hours":0.1,"AshContamination":7},
          "GoodCarrier": {"CarriedGood":{"Type":"Uncountable","GoodAmount":{"Good":"ContaminatedAsh","Amount":1}}},
          "GoodReserver": {"CapacityReservation":{
            "Inventory":"warehouse:Stockpile","FixedAmount":true,"ConsumeGood":false,
            "GoodAmount":{"Good":"ContaminatedAsh","Amount":1}
          }}
        }
        """)!;

    [Fact]
    public void CountsTheSameCargoWithOrWithoutAClaim()
    {
        var state = Returning();
        void Check()
        {
            var saved = new SavedComponents();
            saved.ReadHarvest(JsonSerializer.SerializeToElement(state));
            Assert.Equal(1, saved.Gatherers);
            Assert.Equal(1, saved.CarriedAsh);
        }
        Check();
        state["GoodReserver"]!["CapacityReservation"]!.AsObject().Remove("ConsumeGood");
        Check(); // The native reader defaults this legacy field to false.
        state.AsObject().Remove("GoodReserver");
        Check();
    }

    [Theory]
    [InlineData("GoodReserver.StockReservation", "{}")]
    [InlineData("GoodReserver.CapacityReservation.GoodAmount.Good", "\"FertileAsh\"")]
    [InlineData("GoodReserver.CapacityReservation.GoodAmount.Amount", "2")]
    [InlineData("GoodReserver.CapacityReservation.FixedAmount", "false")]
    [InlineData("GoodReserver.CapacityReservation.ConsumeGood", "true")]
    [InlineData("GoodReserver.CapacityReservation.Inventory", "\"\"")]
    [InlineData("GoodCarrier.CarriedGood.Type", "\"Countable\"")]
    public void RejectsUnrelatedReservationsAndCargo(string path, string json)
    {
        var state = Returning();
        var keys = path.Split('.');
        var parent = keys[..^1].Aggregate(state, (node, key) => node[key]!);
        parent[keys[^1]] = JsonNode.Parse(json);
        var saved = new SavedComponents();
        Assert.Throws<InvalidDataException>(() => saved.ReadHarvest(JsonSerializer.SerializeToElement(state)));
    }
}
