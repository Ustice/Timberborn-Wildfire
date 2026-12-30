using System.Collections;
using System.Reflection;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeSmokeDeletionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ClearingTheWorldSkipsDeletedWorkersButStillReleasesLiveOnes(bool recovered)
    {
        var f = new NativeSmokeDeliveryFixture();
        f.Add(A, worker: true);
        f.Add(B, worker: true);
        var residents = Load(f);
        f.Dispatch(1, true, A, B);
        if (recovered) f.Dispatch(2, false, A);
        var saved = f.History();
        int writes = 0;
        f.OnBonus(A, () => writes++);
        f.OnToggle(A, () => writes++);
        Set(f.Characters[A], "<Alive>k__BackingField", false);
        Delete(f, A);
        Assert.Single((IDictionary)GetField(f.Adapter, "_statusTogglesByBeaverId")!);
        Assert.Single((IDictionary)GetField(f.Adapter, "_penalties")!);
        Assert.Equal(saved, f.History());
        Assert.Equal(0, writes);
        Call(f.Dispatcher, "Clear");
        Assert.Equal(0, writes);
        Assert.Equal(1f, f.Speed(B));
        Assert.False(f.Active(B));
        Call(residents, "Unload");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeletionDuringAStatusCallbackStillStopsDelivery(bool recovering)
    {
        var f = new NativeSmokeDeliveryFixture();
        f.Add(A, worker: true);
        var residents = Load(f);
        if (recovering) f.Dispatch(1, true, A);
        var saved = f.History();
        int toggles = 0;
        f.OnToggle(A, () =>
        {
            toggles++;
            Delete(f, A);
        });
        var error = Assert.Throws<TargetInvocationException>(() => f.Dispatch(4, !recovering, A));
        Assert.Equal(M("Beavers.TimberbornBeaverFieldDeliveryException"), error.InnerException!.GetType());
        Assert.Equal(saved, f.History());
        Assert.Empty((IDictionary)GetField(f.Adapter, "_statusTogglesByBeaverId")!);
        Assert.Empty((IDictionary)GetField(f.Adapter, "_penalties")!);
        Call(f.Dispatcher, "Clear");
        Assert.Equal(1, toggles);
        Call(residents, "Unload");
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("die")]
    [InlineData("unregister")]
    public void LosingTheResidentWhileClearingACoughCannotStartChoking(string change)
    {
        var f = new NativeSmokeDeliveryFixture();
        f.Add(A, worker: true);
        var residents = Load(f);
        for (uint tick = 3; tick <= 21; tick += 3) f.Dispatch(tick, true, A);
        var saved = f.History();
        var statuses = (IDictionary)GetField(f.Adapter, "_statusTogglesByBeaverId")!;
        var choking = Get(statuses[A]!, "Choking")!;
        f.OnToggle(A, () =>
        {
            if (change == "delete") Delete(f, A);
            else if (change == "die") Set(f.Characters[A], "<Alive>k__BackingField", false);
            else Call(f.Registry, "RemoveEntity", Call(f.Registry, "GetEntity", Guid.Parse(A)));
        });

        var error = Assert.Throws<TargetInvocationException>(() => f.Dispatch(24, true, A));

        Assert.Equal(M("Beavers.TimberbornBeaverFieldDeliveryException"), error.InnerException!.GetType());
        Assert.False((bool)Get(choking, "IsActive")!);
        Assert.Equal(.5f, f.Speed(A));
        Assert.Equal(saved, f.History());
        Call(residents, "Unload");
    }

    [Fact]
    public void TeardownCallbackCanDeleteTheNextWorkerWithoutReleasingItsBonus()
    {
        var f = new NativeSmokeDeliveryFixture();
        f.Add(A, worker: true);
        f.Add(B, worker: true);
        var residents = Load(f);
        f.Dispatch(1, true, A, B);
        int written = 0;
        void DeleteOther(string other)
        {
            if (++written == 1) Delete(f, other);
        }
        f.OnBonus(A, () => DeleteOther(B));
        f.OnBonus(B, () => DeleteOther(A));

        Call(f.Dispatcher, "Clear");

        Assert.Equal(1, written);
        Call(residents, "Unload");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeletionOfNextWorkerDoesNotInterruptOtherSmokeReactions(bool recovery)
    {
        const string third = "00000000-0000-0000-0000-000000000003";
        var f = new NativeSmokeDeliveryFixture();
        foreach (var id in new[] { A, B, third }) f.Add(id, worker: true);
        var residents = Load(f);
        if (recovery) f.Dispatch(1, true, A, B, third);
        object? HistoryOf(string id) => f.History().SingleOrDefault(entry => id.Equals(Get(entry, "BeaverId")));
        var before = HistoryOf(B);
        f.OnToggle(A, () => Delete(f, B));
        int writes = 0;
        f.OnToggle(B, () => writes++);
        f.OnBonus(B, () => writes++);

        f.Dispatch(4, !recovery, A, B, third);

        Assert.Equal(0, writes);
        Assert.Equal(before, HistoryOf(B));
        Assert.Equal(1, Get(Get(f.Dispatcher, "Counters")!, "UnsupportedDecisions"));
        foreach (var id in new[] { A, third })
        {
            Assert.Equal(!recovery, f.Active(id));
            Assert.Equal(recovery ? 1f : .5f, f.Speed(id));
            Assert.Equal(!recovery, Get(HistoryOf(id)!, "IsExposed"));
        }
        Call(residents, "Unload");
    }

    private static object Load(NativeSmokeDeliveryFixture f)
    {
        var residents = f.CreateResidents();
        Set(f.Events, "_ready", true);
        Call(residents, "Load");
        return residents;
    }

    private static void Delete(NativeSmokeDeliveryFixture f, string id)
    {
        var entity = Call(f.Registry, "GetEntity", Guid.Parse(id))!;
        var state = entity.GetType().GetField("_entityState", Flags)!;
        state.SetValue(entity, Enum.Parse(state.FieldType, "Initialized"));
        Set(entity, "<RegisteredComponents>k__BackingField",
            Activator.CreateInstance(typeof(List<>).MakeGenericType(T("Timberborn.EntitySystem", "IRegisteredComponent"))));
        Set(entity, "_entityComponentRegistry", Blank(T("Timberborn.EntitySystem", "EntityComponentRegistry")));
        Set(entity, "_eventBus", f.Events);

        // Exercise EntityComponent.Delete and its real event, without unrelated
        // Unity component teardown or the final GameObject destruction.
        var beaver = Blank(T("Timberborn.Beavers", "Beaver"));
        NativeManagedTestContext.ProxyContracts.AttachComponents([entity, beaver],
            beaver.GetType(), T("Timberborn.EntitySystem", "IDeletableEntity"));
        Call(entity, "Delete");
        Assert.True((bool)Get(entity, "Deleted")!);
        Call(f.Registry, "RemoveEntity", entity);
    }
}
