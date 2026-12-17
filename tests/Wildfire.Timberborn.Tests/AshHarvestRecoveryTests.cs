namespace Wildfire.Timberborn.Tests;

public sealed class AshHarvestRecoveryTests
{
    [Theory]
    [InlineData("FertileAsh", 0, true)]
    [InlineData("ContaminatedAsh", 5, false)]
    public void LostCapacityPreservesTheExactNativeUnitOnce(string good, int grade, bool carrierFirst)
    {
        using var f = new NativeReservationFixture(good);
        var cargo = f.CreateAshCargo(out var carrier, out var cycle, grade);
        f.Call(cycle, "Restore", (int)Ash.AshHarvestPhase.HoldingForDeposit, .1f);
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
    [InlineData(false, true, "FertileAsh")]
    [InlineData(true, false, "FertileAsh")]
    [InlineData(true, true, "ContaminatedAsh")]
    public void PhaseAloneCannotRestoreUnobservedDeadOrWrongGradeCargo(bool loaded, bool alive, string good)
    {
        using var f = new NativeReservationFixture(good);
        var cargo = f.CreateAshCargo(out var carrier, out var cycle, 0);
        f.Call(cycle, "Restore", (int)Ash.AshHarvestPhase.Returning, 0f);
        f.Call(cargo, "BeginLoad");
        if (loaded) Load(f, carrier);
        f.Call(carrier, "EmptyHands");
        f.Call(cargo, "CompleteLoad", alive);
        Assert.Equal(true, f.Get(cargo, "Empty"));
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
