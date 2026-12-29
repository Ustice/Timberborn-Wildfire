using System.Runtime.CompilerServices;
using Wildfire.Core;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;
using static Wildfire.Timberborn.Tests.NativeSoilFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class AirResponseOrderTests
{
    private sealed record Device(Guid Id, int Outlet, bool Active = true);
    private static readonly Device West = new(new Guid("00000000-0000-0000-0000-000000000001"), 1);
    private static readonly Device East = new(new Guid("00000000-0000-0000-0000-000000000002"), 3);

    private static object ControlsWithoutWorld() =>
        Activator.CreateInstance(Mod("Runtime.SmokeControls"), Flags, null, [null, null, null], null)!;

    [Fact]
    public void FinishedFanCallbacksKeepTheReplacementUntilItsOwnExit()
    {
        var controls = ControlsWithoutWorld();
        var runtime = RuntimeHelpers.GetUninitializedObject(Mod("Runtime.TimberbornFireRuntime"));
        Set(runtime, "<SmokeControls>k__BackingField", controls);
        object Finish()
        {
            var entity = RuntimeHelpers.GetUninitializedObject(T("EntitySystem.EntityComponent"));
            Set(entity, "<EntityId>k__BackingField", West.Id);
            var fan = Activator.CreateInstance(Mod("Fan.SmokeFan"), runtime)!;
            Native.AttachComponents([entity, fan]);
            Call(fan, "OnEnterFinishedState");
            return fan;
        }

        var first = Finish();
        var replacement = Finish();
        Call(first, "OnExitFinishedState");
        Assert.True((bool)Get(controls, "HasDevices"));
        Assert.Same(replacement, Call(Get(controls, "Fans"), "At", 0));
        Call(replacement, "OnExitFinishedState");
        Assert.False((bool)Get(controls, "HasDevices"));
    }

    [Fact]
    public void StationaryFieldAgesPaidMistOnlyAfterCommitWithoutReadingTheDistrictOrField()
    {
        var controls = ControlsWithoutWorld();
        var towers = Get(controls, "Towers");
        var paid = Activator.CreateInstance(Mod("Mist.MistTower"), new object?[] { null, null })!;
        var idle = Activator.CreateInstance(Mod("Mist.MistTower"), new object?[] { null, null })!;
        Call(towers, "Register", East.Id, idle);
        Call(towers, "Register", West.Id, paid);
        // Six columns with two charges and two steps left from the refill trial.
        Set(paid, "<Cloud>k__BackingField", new MistCurtain(10922));
        Set(idle, "<LastDemand>k__BackingField", MistDemand.AshBlocked);

        var steps = new FireSimStepCoordinator(12, 6);
        var backend = new Capture();
        Call(controls, "AgeMist", steps);
        Assert.Equal(MistDemand.None, Get(idle, "LastDemand"));
        Assert.Equal(new MistCurtain(10922), Get(paid, "Cloud"));
        steps.Tick(backend);
        Assert.Equal(new MistCurtain(6826), Get(paid, "Cloud"));
        Call(controls, "AgeMist", steps);
        steps.Tick(backend);
        Assert.Equal(default(MistCurtain), Get(paid, "Cloud"));
        Assert.Equal(default(MistCurtain), Get(idle, "Cloud"));
        Assert.Empty(backend.Changes);
    }

    [Fact]
    public void LateRemovalCannotUnregisterAReplacementWithTheSameSavedId()
    {
        var order = new AirResponseOrder<Device>();
        var replacement = West with { };
        order.Register(West.Id, West);
        order.Register(West.Id, replacement);
        order.Remove(West.Id, West);
        Assert.Equal(1, order.Count);
        Assert.Same(replacement, order.At(0));
    }

    [Theory]
    [InlineData(20u, 1)]
    [InlineData(21u, 3)]
    public void RegistrationOrderCannotFlipTheFanOutletOrChargeTheOtherTower(uint tick, int outlet)
    {
        var order = new AirResponseOrder<Device>();
        order.Register(West.Id, West);
        order.Register(East.Id, East);
        CheckOffers(order, tick, outlet);

        // A load or a repair can register the same buildings in reverse order.
        order.Remove(West.Id, West);
        CheckOffers(order, tick, East.Outlet);
        order.Register(West.Id, West);
        CheckOffers(order, tick, outlet);
    }

    [Fact]
    public void AnIdleBuildingDoesNotChangeWhichOutletGetsSmoke()
    {
        var order = new AirResponseOrder<Device>();
        var idle = new Device(new Guid("00000000-0000-0000-0000-000000000003"), 5, Active: false);
        order.Register(West.Id, West);
        order.Register(East.Id, East);
        order.Register(idle.Id, idle);
        CheckOffers(order, 2, West.Outlet);
        CheckOffers(order, 3, East.Outlet);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 3)]
    public void ChimneysUseThePlanEvenWhenSavingInvalidatedThePreviousRead(bool save, int reads)
    {
        var step = new FireSimStepCoordinator(12, 6);
        var backend = new Field();
        step.StageSettledField(backend, 5);
        if (save) step.CaptureSnapshot(backend);
        Assert.Equal(!save, step.TryBorrowSettledField(backend, step.CurrentTick, out _, out _));

        var outlets = new ExhaustOutlets();
        outlets.Add(1);
        outlets.Add(3);
        step.PlanSettledField(backend, field =>
        {
            outlets.Offer(step, field);
            return field.Tick;
        });
        var flood = new FireSimChange(3, SetWater: 2);
        step.RegisterChange(flood);
        step.Tick(backend);
        Assert.Equal([new(1, SetHeat: 4, SetSmoke: 4), flood], backend.Changes);
        Assert.Equal(reads, backend.Reads);
    }

    [Fact]
    public void OutletRespectsNewObstructionsAndDoesNotReplayOnTheNextPlan()
    {
        var step = new FireSimStepCoordinator(12, 6);
        var backend = new Field();
        var outlets = new ExhaustOutlets();
        outlets.Add(1);
        backend.Buffers.Cells[1] = PackedCell.SetWater(0, 1);
        void Plan() => step.PlanSettledField(backend, field =>
        {
            outlets.Offer(step, field);
            return field.Tick;
        });

        Plan();
        Assert.False(step.HasExhaust);
        backend.Buffers.Cells[1] = 0;
        Plan();
        Assert.False(step.HasExhaust);
        outlets.Add(1);
        outlets.Clear();
        Plan();
        Assert.False(step.HasExhaust);
    }

    private sealed class Field : Capture, IFireSimRestBackend
    {
        internal int Reads { get; private set; }
        internal FireSimSnapshotBuffers Buffers { get; } = FireSimSnapshotBuffers.Allocate(12);
        public FireGrid SnapshotGrid => new(12, 1, 1);
        public FireSimParameters SnapshotParameters => FireSimParameters.Default;
        public uint SnapshotSeed => 17;
        public void CompleteRest(uint tick) => throw new InvalidOperationException("Exhaust must wake the field.");

        public FireSimSnapshotBuffers ReadSnapshotBuffers()
        {
            Reads++;
            return Buffers;
        }
    }

    private static void CheckOffers(AirResponseOrder<Device> order, uint tick, int outlet)
    {
        var step = new FireSimStepCoordinator(12, 6);
        step.RestoreTick(tick);
        var backend = new Capture();
        var smoke = WildfireTransportFieldState.Empty with { Smoke = 4, SmokeContamination = 5 };
        var strip = new MistColumn[MistCurtain.Width];
        strip[2] = new(6, 7, WildfireTransportFieldState.Empty, smoke, false, true);
        var paid = new List<int>();
        for (int i = 0; i < order.Count; i++)
        {
            var device = order.At(i);
            if (!device.Active) continue;
            step.OfferFan(default, FanDraft.FullPower,
                [new(2, smoke), new(device.Outlet, WildfireTransportFieldState.Empty)], _ => { });
            step.OfferMist(default, strip, _ => paid.Add(device.Outlet));
        }
        step.Tick(backend);
        Assert.Equal([outlet], paid);
        Assert.Contains(new FireSimChange(outlet, SetSmoke: 2, SetSmokeContamination: 5), backend.Changes);
        Assert.Equal(4, backend.Changes.Length);
    }

    private class Capture : IFireSimStepBackend
    {
        public FireSimChange[] Changes { get; private set; } = [];
        public void ResetDeltaCounter(uint tick) { }
        public void ApplyExternalChanges(uint tick, FireSimChange[] changes) => Changes = changes;
        public void Simulate(uint tick) { }
        public CellDelta[] ReadDeltas(uint tick) => [];
        public void SwapBuffers(uint tick) { }
    }
}
