using System.Reflection;
using System.Runtime.CompilerServices;
using static Wildfire.Timberborn.Tests.NativeCarryActor;

namespace Wildfire.Timberborn.Tests;

// Replay GoodCarrierCapacityReserver.PostLoadEntity emptying a load when
// the district has no space. Either entity component may deserialize first.
public sealed class CarryEmergencyLoadTests
{
    [Theory]
    [InlineData("Available", true)]
    [InlineData("Unavailable", false)]
    public void RestoresOnlyTheActualLoadOnceBeforePausedPlay(string kind, bool handsFirst)
    {
        using var actor = new NativeCarryActor(false);
        if (!handsFirst) actor.LoadHeld();
        var cargo = Fill(actor, kind);
        if (handsFirst) actor.LoadHeld();
        Drop(actor);
        Finish(actor);
        Assert.Equal(cargo, Goods(actor));
        Drop(actor);
        Finish(actor);
        Assert.False(Carrying(actor));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("dead")]
    [InlineData("deleted")]
    [InlineData("foreign owner")]
    [InlineData("other goods")]
    [InlineData("uncountable")]
    public void DoesNotInferCargoFromAnEmergencyPhase(string scenario)
    {
        using var actor = new NativeCarryActor(false);
        actor.LoadHeld();
        if (scenario != "missing")
        {
            Fill(actor, scenario == "uncountable" ? "Uncountable" : "Available");
            Drop(actor);
        }
        if (scenario == "dead") Set(actor.Character, "<Alive>k__BackingField", false);
        if (scenario == "deleted") actor.Call("DeleteEntity");
        if (scenario == "foreign owner") Set(actor.Manager, "_runningExecutor", actor.Delivery);
        if (scenario == "other goods") { Fill(actor, "Unavailable"); Drop(actor); }
        Finish(actor);
        Assert.False(Carrying(actor));
    }

    [Theory]
    [InlineData("Stock")]
    [InlineData("Capacity")]
    public void AReservationStillOwnedByNativeCodePreventsRestoration(string kind)
    {
        using var actor = new NativeCarryActor(false);
        actor.LoadHeld();
        Fill(actor, "Unavailable");
        Drop(actor);
        var inventory = RuntimeHelpers.GetUninitializedObject(actor.T("InventorySystem.Inventory"));
        var amount = Activator.CreateInstance(actor.T("Goods.GoodAmount"), "Water", 4)!;
        var claim = Activator.CreateInstance(actor.T("InventorySystem.GoodReservation"), inventory, amount, true, false)!;
        Set(actor.Reserver, "<" + kind + "Reservation>k__BackingField", claim);
        Finish(actor);
        Assert.False(Carrying(actor));
    }

    [Fact]
    public void FailureAfterHandsChangeBlocksSavingAndCannotReplayTheLoad()
    {
        using var actor = new NativeCarryActor(false);
        actor.LoadHeld();
        var cargo = Fill(actor, "Unavailable");
        Drop(actor);
        var changed = actor.Hands.GetType().GetEvent("CarriedGoodsChanged")!;
        var handler = typeof(CarryEmergencyLoadTests).GetMethod(nameof(Fail), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(actor.T("Carrying.CarriedGoodsChangedEventArgs")).CreateDelegate(changed.EventHandlerType!);
        changed.AddEventHandler(actor.Hands, handler);
        var failure = Assert.Throws<TargetInvocationException>(() => Finish(actor));
        Assert.Equal("listener", failure.InnerException!.Message);
        Assert.Equal(cargo, Goods(actor));
        changed.RemoveEventHandler(actor.Hands, handler);
        Assert.Throws<TargetInvocationException>(() => actor.Save());
        Drop(actor);
        Finish(actor);
        Assert.False(Carrying(actor));
    }

    private static void Fail<T>(object sender, T change) => throw new InvalidOperationException("listener");

    private static object Fill(NativeCarryActor actor, string kind)
    {
        var amount = Activator.CreateInstance(actor.T("Goods.GoodAmount"), "Water", 4)!;
        var type = Enum.Parse(actor.T("Carrying.CarriedGoodType"), kind);
        var load = Activator.CreateInstance(actor.T("Carrying.CarriedGood"), amount, type)!;
        actor.Hands.GetType().GetMethod("PutGoodsInHands")!.Invoke(actor.Hands, [load]);
        return load;
    }

    private static object Goods(NativeCarryActor actor) =>
        actor.Hands.GetType().GetProperty("CarriedGood")!.GetValue(actor.Hands)!;

    private static bool Carrying(NativeCarryActor actor) =>
        (bool)actor.Hands.GetType().GetProperty("IsCarrying")!.GetValue(actor.Hands)!;

    private static void Drop(NativeCarryActor actor) => actor.Hands.GetType().GetMethod("EmptyHands")!.Invoke(actor.Hands, null);

    private static void Finish(NativeCarryActor actor)
    {
        actor.Call("PostLoadEntity");
        actor.Session.GetType().GetMethod("UpdateSingleton")!.Invoke(actor.Session, null);
    }
}
