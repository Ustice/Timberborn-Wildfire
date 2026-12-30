using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json.Nodes;
using Wildfire.Timberborn.Ash;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class AshHarvestRecoveryTests
{
    [Theory]
    [InlineData("FertileAsh", 0, false)]
    [InlineData("ContaminatedAsh", 4, true)]
    public void AStaleSlotCannotCompletePickupOrDeposit(string good, int grade, bool returning)
    {
        using var f = new NativeReservationFixture(good);
        var cargo = f.CreateAshCargo(out var carrier, out var cycle, grade);
        var phase = returning ? AshHarvestPhase.Returning : AshHarvestPhase.ReadyToCollect;
        f.Call(cycle, "Restore", (int)phase, 0f);
        if (returning) Load(f, carrier);
        f.Reserve(capacity: true);
        f.Disable();

        // A stale native reference still needs cleanup, but cannot be used.
        var error = Assert.Throws<TargetInvocationException>(() => returning
            ? f.Call(cargo, "TryDeposit")
            : f.Call(cargo, "Receive", (byte)0));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.Equal(phase.ToString(), f.Get(cycle, "Phase")!.ToString());
        Assert.Equal(returning, f.Get(cargo, "IsOwnedUnit"));
        Assert.Same(f.Inventory, f.ReservedInventory(capacity: true));
        Assert.Equal(0, f.Call(f.Inventory, "AmountInStock", good));
        f.Call(f.Resources, "ThrowIfSaveUnsafe");
    }

    [Theory]
    [InlineData("FertileAsh", 0)]
    [InlineData("ContaminatedAsh", 7)]
    public void AReservedLastSlotSurvivesUntilTheWarehouseChangesItsFilter(string good, int grade)
    {
        using var f = new NativeReservationFixture(good);
        var filter = f.SingleGoodFilter(good);
        var cargo = f.CreateAshCargo(grade);
        f.Reserve(capacity: true);
        Assert.Equal(false, f.Call(f.Inventory, "HasUnreservedCapacity", f.Amount));
        Assert.Equal(true, f.Call(cargo, "AcceptsReservedUnit", f.Inventory));
        f.Call(filter, "Allow", "Kohlrabi");
        Assert.Equal(1, f.Reserved(stock: false));
        Assert.Equal(false, f.Call(cargo, "AcceptsReservedUnit", f.Inventory));
        f.Call(filter, "Allow", good);
        Assert.Equal(true, f.Call(cargo, "AcceptsReservedUnit", f.Inventory));
        Assert.Equal(false, f.Call(f.Inventory, "HasUnreservedCapacity", f.Amount));
        f.Call(filter, "Allow", "Kohlrabi");
        f.Call(f.Inventory, "UnreserveCapacity", f.Amount);
        Assert.Equal(false, f.Call(f.Inventory, "HasUnreservedCapacity", f.Amount));
        f.Call(filter, "Allow", good);
        Assert.Equal(true, f.Call(f.Inventory, "HasUnreservedCapacity", f.Amount));
    }

    [Theory]
    [InlineData("FertileAsh", 0, true)]
    [InlineData("ContaminatedAsh", 5, false)]
    public void LostCapacityPreservesTheExactNativeUnitOnce(string good, int grade, bool carrierFirst)
    {
        using var f = new NativeReservationFixture(good);
        var cargo = f.CreateAshCargo(out var carrier, out var cycle, grade);
        f.Call(cycle, "Restore", (int)AshHarvestPhase.HoldingForDeposit, .1f);
        if (carrierFirst) Load(f, carrier);
        f.Call(cargo, "BeginLoad");
        if (!carrierFirst) Load(f, carrier);
        f.Call(carrier, "EmptyHands");
        f.Call(cargo, "CompleteLoad", true);
        Assert.Equal(true, f.Get(cargo, "IsOwnedUnit"));
        f.Call(carrier, "EmptyHands");
        f.Call(cargo, "CompleteLoad", true);
        Assert.Equal(true, f.Get(cargo, "Empty"));
    }

    [Theory]
    [InlineData("FertileAsh", true)]
    [InlineData("FertileAsh", false)]
    [InlineData("ContaminatedAsh", true)]
    [InlineData("ContaminatedAsh", false)]
    public void ASecondLoadCannotBeClaimedAsTheSavedHarvest(string firstGood, bool carrierFirst)
    {
        using var first = new NativeReservationFixture(firstGood, Native);
        using var f = new NativeReservationFixture("FertileAsh", Native);
        var cargo = f.CreateAshCargo(out var carrier, out var cycle, 0);
        f.Call(cycle, "Restore", (int)AshHarvestPhase.Returning, 0f);
        if (carrierFirst) Load(first, carrier);
        f.Call(cargo, "BeginLoad");
        if (!carrierFirst) Load(first, carrier);
        f.Call(carrier, "EmptyHands");

        // Another transfer used the empty hands before post-load finished.
        Load(f, carrier);
        f.Call(carrier, "EmptyHands");
        f.Call(cargo, "CompleteLoad", true);
        Assert.Equal(true, f.Get(cargo, "Empty"));
    }

    [Theory]
    [InlineData(false, true, "FertileAsh")]
    [InlineData(true, false, "FertileAsh")]
    [InlineData(true, true, "ContaminatedAsh")]
    public void PhaseAloneCannotRestoreUnobservedDeadOrWrongGradeCargo(bool loaded, bool alive, string good)
    {
        using var f = new NativeReservationFixture(good);
        var cargo = f.CreateAshCargo(out var carrier, out var cycle, 0);
        f.Call(cycle, "Restore", (int)AshHarvestPhase.Returning, 0f);
        f.Call(cargo, "BeginLoad");
        if (loaded) Load(f, carrier);
        f.Call(carrier, "EmptyHands");
        f.Call(cargo, "CompleteLoad", alive);
        Assert.Equal(true, f.Get(cargo, "Empty"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AshSetDownNeverEmptiesAReplacementLoad(bool replace)
    {
        using var f = new NativeReservationFixture("FertileAsh", Native);
        using var other = new NativeReservationFixture("ContaminatedAsh", Native);
        var cargo = f.CreateAshCargo(out var carrier, out var cycle, 0);
        f.Call(cycle, "Restore", (int)AshHarvestPhase.HoldingForDeposit, 0f);
        Load(f, carrier);

        int placements = 0;
        Action<object> placed = amount =>
        {
            Assert.Equal(f.Amount, amount);
            placements++;
            if (!replace) return;
            f.Call(carrier, "EmptyHands");
            Load(other, carrier);
        };
        // Bind Action<GoodAmount> in the native assembly context.
        var unit = Expression.Parameter(f.Amount.GetType());
        var place = Expression.Lambda(Expression.Invoke(Expression.Constant(placed),
            Expression.Convert(unit, typeof(object))), unit).Compile();
        if (replace)
        {
            var error = Record.Exception(() => f.Call(cargo, "SetDown", place));
            Assert.Equal(other.Amount, f.Get(f.Get(carrier, "CarriedGood")!, "GoodAmount"));
            Assert.IsType<InvalidOperationException>(Assert.IsType<TargetInvocationException>(error).InnerException);
            Assert.Equal(true, f.Get(f.Resources, "IsIndeterminate"));
        }
        else
        {
            f.Call(cargo, "SetDown", place);
            Assert.Equal(true, f.Get(cargo, "Empty"));
            Assert.Equal("Idle", f.Get(cycle, "Phase")!.ToString());
            f.Call(f.Resources, "ThrowIfSaveUnsafe");
        }
        Assert.Equal(1, placements);
    }

    [Theory]
    [InlineData(AshHarvestPhase.Approaching, 0, "Approaching")]
    [InlineData(AshHarvestPhase.Harvesting, 0, "Harvesting")]
    [InlineData(AshHarvestPhase.ReadyToCollect, 0, "WaitingReceipt")]
    [InlineData(AshHarvestPhase.ReadyToCollect, 4, "WaitingReceipt")]
    [InlineData(AshHarvestPhase.ReadyToCollect, 7, "WaitingReceipt")]
    [InlineData(AshHarvestPhase.Returning, 7, "Returning")]
    [InlineData(AshHarvestPhase.HoldingForDeposit, 0, "Holding")]
    [InlineData(AshHarvestPhase.HoldingForDeposit, 7, "Holding")]
    public void PausedLoadDescribesTheSavedJobBeforeTheWorkerMoves(AshHarvestPhase phase, int grade, string status)
    {
        const string key = "Wildfire.AshHarvestExecutor";
        // A flag can disappear while the worker is carrying one unit. No
        // workplace, stock reservation or movement is needed to describe it.
        var state = NativeEntityWorld.AdultComponents();
        var job = new JsonObject
        {
            ["Phase"] = (int)phase, ["Hours"] = .09375f, ["Cell"] = 7,
            ["Target"] = new JsonObject { ["X"] = 2.5f, ["Y"] = 1f, ["Z"] = 3.5f }
        };
        if (grade != 0) job["AshContamination"] = grade;
        state[key] = job;

        using var f = new NativeReservationFixture(grade == 0 ? "FertileAsh" : "ContaminatedAsh", Native);
        var cargo = f.CreateAshCargo(out var carrier, out var cycle, 0);
        var recovery = Activator.CreateInstance(Mod("Ash.AshHarvestRecovery"), new object?[] { null, null })!;
        var actor = Activator.CreateInstance(Mod("Ash.AshHarvestExecutor"), null, null, f.Resources, null, null, recovery)!;
        Set(actor, "_cycle", cycle);
        Set(actor, "_cargo", cargo);
        var world = new NativeEntityWorld(Native);
        f.Call(actor, "Load", world.Loader(state.Root.ToJsonString()));
        if (phase is AshHarvestPhase.Returning or AshHarvestPhase.HoldingForDeposit) Load(f, carrier);

        // A second offer must leave the saved trip intact, even before the first owned tick.
        var otherTarget = Activator.CreateInstance(Mod("Runtime.AshHarvestTarget"));
        Assert.Equal(false, f.Call(actor, "TryLaunch", null, f.Inventory, otherTarget));
        Assert.Equal(false, f.Get(cargo, "HasAnyReservation"));

        // Only an outbound worker competes for another gatherer's deposit.
        // Different contamination bands can share the same output good.
        var survey = Activator.CreateInstance(Mod("Ash.AshTripSurvey"))!;
        f.Call(actor, "ReportTrip", survey);
        bool outbound = phase is AshHarvestPhase.Approaching or AshHarvestPhase.Harvesting or AshHarvestPhase.ReadyToCollect;
        Assert.Equal(outbound, f.Call(survey, "Reserved", 7, (byte)grade));
        Assert.Equal(false, f.Call(survey, "Reserved", 8, (byte)grade));
        Assert.Equal(false, f.Call(survey, "Reserved", 7, (byte)(grade == 7 ? 4 : 7)));

        var saved = world.SaveAdult(saver => f.Call(actor, "Save", saver));
        Assert.True(JsonNode.DeepEquals(job, saved[key]), saved.ToJsonString());
        Assert.Equal("Wildfire.Ash." + status, f.Get(actor, "StatusKey"));
    }

    private static void Load(NativeReservationFixture f, object carrier)
    {
        var assembly = carrier.GetType().Assembly;
        var type = assembly.GetType("Timberborn.Carrying.CarriedGoodType")!;
        var unit = Activator.CreateInstance(assembly.GetType("Timberborn.Carrying.CarriedGood")!,
            f.Amount, Enum.Parse(type, "Uncountable"));
        f.Call(carrier, "PutGoodsInHands", unit);
    }
}
