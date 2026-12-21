using Wildfire.Core;

namespace Wildfire.Core.Tests;

public sealed partial class FireSimStepCoordinatorTests
{
    private static MistColumn[] Plume(byte smoke = 6, byte grade = 5, byte ash = 0, byte ashGrade = 0,
        bool allowed = true, bool hot = false)
    {
        var strip = new MistColumn[MistCurtain.Width];
        strip[2] = new(1, 5,
            WildfireTransportFieldState.Empty with { Ash = ash, AshContamination = ashGrade },
            WildfireTransportFieldState.Empty with { Smoke = smoke, SmokeContamination = grade }, hot, allowed);
        return strip;
    }

    [Fact]
    public void AFullStreetOnlyAsksForCleanupUntilAnotherColumnCanUseWater()
    {
        var strip = Plume(ash: 3, ashGrade: 5);
        Assert.Equal(MistDemand.AshBlocked, MistCurtain.Assess(strip));
        strip[4] = Plume(ash: 1, ashGrade: 0)[2] with { Lower = 2, Upper = 6 };
        Assert.Equal(MistDemand.AshBlocked, MistCurtain.Assess(strip));
        strip[4] = strip[4] with { Hot = true };
        Assert.Equal(MistDemand.Spray, MistCurtain.Assess(strip));
        strip[4] = strip[4] with { Hot = false, Floor = WildfireTransportFieldState.Empty };
        Assert.Equal(MistDemand.Spray, MistCurtain.Assess(strip));
        var coordinator = new FireSimStepCoordinator(12, 4);
        int paid = 0;
        coordinator.OfferMist(default, strip, _ => paid++);
        var backend = new RecordingBackend();
        coordinator.Tick(backend);
        Assert.Equal(1, paid);
        Assert.Equal(4, backend.AppliedChanges.Length);
        Assert.Null(backend.AppliedChanges[0].AddAsh);
        Assert.Equal((byte)1, backend.AppliedChanges[2].AddAsh);
        Assert.Equal((byte)5, backend.AppliedChanges[2].SetAshContamination);
    }

    [Fact]
    public void ThinSmokeSourcesAndProtectedOrClaimedAshDoNotAskForCleanup()
    {
        Assert.Equal(MistDemand.None, MistCurtain.Assess(Plume(smoke: 1, ash: 3)));
        Assert.Equal(MistDemand.None, MistCurtain.Assess(Plume(ash: 3, allowed: false)));
        var street = Plume(ash: 3);
        street[2] = street[2] with { Floor = street[2].Floor with { Source = true } };
        Assert.Equal(MistDemand.None, MistCurtain.Assess(street));
    }

    [Fact]
    public void MistCommitsOnceAfterSwapAndAgesAcrossRestoredSteps()
    {
        var coordinator = new FireSimStepCoordinator(12, 3);
        var backend = new RecordingBackend();
        MistCurtain mist = default;
        int payments = 0;
        for (int i = 0; i < 3; i++)
        {
            var restored = new MistCurtain(mist.Packed);
            coordinator.OfferMist(restored, Plume((byte)(6 - 2 * i), ash: (byte)i, ashGrade: 5), state =>
            {
                Assert.Equal($"swap:{i + 1}", backend.Events.Last());
                if (!restored.Active) payments++;
                mist = state;
            });
            var native = new FireSimChange(8, AddWater: 1);
            Assert.NotNull(coordinator.TryTickWithInput(backend, native, () => Assert.Equal(native, backend.AppliedChanges.Last())));
            Assert.Equal(i == 2 ? 1 : 3, backend.AppliedChanges.Length);
            if (i == 2) continue;
            byte? water = i == 0 ? (byte)1 : null;
            Assert.Equal(new FireSimChange(1, AddAsh: 1, SetAshContamination: 5, AddWater: water), backend.AppliedChanges[0]);
            Assert.Equal(new FireSimChange(5, SetSmoke: (byte)(4 - 2 * i), SetSmokeContamination: 5, AddWater: water), backend.AppliedChanges[1]);
        }
        Assert.Equal(1, payments);
        Assert.False(mist.Active);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(5, 4)]
    [InlineData(8, 2)]
    public void PendingInputsOrInsufficientRoomNeverSplitOrReplayMist(int cell, int capacity)
    {
        var coordinator = new FireSimStepCoordinator(12, capacity);
        var backend = new RecordingBackend();
        coordinator.OfferMist(default, Plume(), _ => Assert.Fail("Spent water"));
        var edit = new FireSimChange(cell, SetSmoke: 4);
        coordinator.RegisterChange(edit);
        coordinator.Tick(backend);
        Assert.Equal([edit], backend.AppliedChanges);
        coordinator.Tick(backend);
        Assert.DoesNotContain("apply:2", backend.Events);
    }

    [Fact]
    public void FailedSwapNeverDebitsMist()
    {
        var coordinator = new FireSimStepCoordinator(12, 4);
        var backend = new RecordingBackend { FailingStage = "swap" };
        bool spent = false;
        coordinator.OfferMist(default, Plume(), _ => spent = true);
        Assert.Throws<FireSimStepInputException>(() => coordinator.Tick(backend));
        Assert.False(spent);
    }

    [Fact]
    public void MistConservesSmokeGradeAndNeverOverwritesBlockedAsh()
    {
        for (byte grade = 0; grade <= 7; grade++)
        for (byte ashGrade = 0; ashGrade <= 7; ashGrade++)
        for (byte ash = 0; ash <= 3; ash++)
        for (byte smoke = 0; smoke <= 7; smoke++)
        foreach (bool allowed in new[] { true, false })
        {
            var coordinator = new FireSimStepCoordinator(12, 2);
            var backend = new RecordingBackend();
            bool paid = false;
            coordinator.OfferMist(default, Plume(smoke, grade, ash, ashGrade, allowed), _ => paid = true);
            coordinator.Tick(backend);
            bool take = allowed && smoke >= 2 && ash < 3 && (ash == 0 || grade == ashGrade);
            Assert.Equal(take, paid);
            if (!take) { Assert.Empty(backend.AppliedChanges); continue; }
            var edits = backend.AppliedChanges;
            Assert.Equal(2, edits.Length);
            Assert.Equal(grade, edits[0].SetAshContamination);
            Assert.Equal((byte)1, edits[0].AddAsh);
            Assert.Equal((byte)(smoke - 2), edits[1].SetSmoke);
            Assert.Equal(smoke == 2 ? (byte)0 : grade, edits[1].SetSmokeContamination);
            foreach (var edit in edits) FireSimGpuProtocol.EncodeChange(edit);
        }
    }

    [Fact]
    public void LingeringMistExpiresEvenWhenTheStreetBecomesBlocked()
    {
        var coordinator = new FireSimStepCoordinator(12, 2);
        var backend = new RecordingBackend();
        MistCurtain cloud = default;
        var hotOnly = Plume(smoke: 0, hot: true);
        coordinator.OfferMist(default, hotOnly, next => cloud = next);
        coordinator.Tick(backend);
        Assert.Equal([new FireSimChange(1, AddWater: 1), new FireSimChange(5, AddWater: 1)], backend.AppliedChanges);
        Assert.True(cloud.Active);
        coordinator.OfferMist(cloud, Plume(), next => cloud = next);
        coordinator.RegisterChange(new FireSimChange(8, SetWater: 2));
        coordinator.Tick(backend);
        Assert.Equal([new FireSimChange(8, SetWater: 2)], backend.AppliedChanges);
        Assert.True(cloud.Active);
        coordinator.OfferMist(cloud, new MistColumn[MistCurtain.Width], next => cloud = next);
        coordinator.Tick(backend);
        Assert.False(cloud.Active);
        Assert.DoesNotContain("apply:3", backend.Events);
    }

    [Fact]
    public void OverlappingTowersCannotCountTheSameSmokeTwice()
    {
        var coordinator = new FireSimStepCoordinator(12, 8);
        var backend = new RecordingBackend();
        int paid = 0;
        coordinator.OfferMist(default, Plume(), _ => paid++);
        coordinator.OfferMist(default, Plume(), _ => paid++);
        coordinator.Tick(backend);
        Assert.Equal(1, paid);
        Assert.Equal(2, backend.AppliedChanges.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PaidDropletsCatchTheNextPlumeBeforeANeighborOpensItsTank(bool neighborFirst)
    {
        var steps = new FireSimStepCoordinator(12, 4);
        var backend = new RecordingBackend();
        MistCurtain paid = default;
        steps.OfferMist(default, Plume(smoke: 0, hot: true), cloud => paid = cloud);
        steps.Tick(backend);

        // The two towers face the same tile from different positions.
        var neighbor = Plume(smoke: 3);
        neighbor[4] = neighbor[2];
        neighbor[2] = default;
        bool spent = false;
        void OfferNeighbor() => steps.OfferMist(default, neighbor, _ => spent = true);
        if (neighborFirst) OfferNeighbor();
        steps.OfferMist(new(paid.Packed), Plume(smoke: 3), cloud => paid = cloud);
        if (!neighborFirst) OfferNeighbor();
        steps.Tick(backend);
        Assert.False(spent);

        Assert.Equal(2, backend.AppliedChanges.Length);
        Assert.Equal(new FireSimChange(1, AddAsh: 1, SetAshContamination: 5), backend.AppliedChanges[0]);
        Assert.Equal(new FireSimChange(5, SetSmoke: 1, SetSmokeContamination: 5), backend.AppliedChanges[1]);
        Assert.True(paid.Active);
        steps.OfferMist(paid, Plume(smoke: 2, ash: 1, ashGrade: 5), cloud => paid = cloud);
        steps.Tick(backend);
        Assert.False(paid.Active);
        Assert.Null(backend.AppliedChanges[0].AddWater);
    }

    [Fact]
    public void AHotTileStillGetsFreshWaterWhenPaidDropletsCanOnlySettleSmoke()
    {
        var steps = new FireSimStepCoordinator(12, 4);
        var backend = new RecordingBackend();
        MistCurtain paid = default, neighbor = default;
        steps.OfferMist(default, Plume(smoke: 0, hot: true), cloud => paid = cloud);
        steps.Tick(backend);
        var hot = Plume(smoke: 3, hot: true);
        steps.OfferMist(paid, hot, cloud => paid = cloud);
        steps.OfferMist(default, hot, cloud => neighbor = cloud);
        steps.Tick(backend);
        Assert.True(neighbor.Active);
        Assert.Equal(2, backend.AppliedChanges.Length);
        Assert.Equal(new FireSimChange(1, AddWater: 1, AddAsh: 1, SetAshContamination: 5), backend.AppliedChanges[0]);
        Assert.Equal(new FireSimChange(5, AddWater: 1, SetSmoke: 1, SetSmokeContamination: 5), backend.AppliedChanges[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASharedStreetOnlyNeedsMoreWaterForAnUncoveredTile(bool blocked)
    {
        var steps = new FireSimStepCoordinator(12, 6);
        var backend = new RecordingBackend();
        MistCurtain paid = default, neighbor = default;
        steps.OfferMist(default, Plume(smoke: 0, hot: true), cloud => paid = cloud);
        steps.Tick(backend);

        var strip = Plume(smoke: 3);
        strip[3] = Plume(smoke: 0, hot: true)[2] with { Lower = 2, Upper = 6 };
        steps.OfferMist(default, strip, cloud => neighbor = cloud);
        steps.OfferMist(paid, Plume(smoke: 3), cloud => paid = cloud);
        if (blocked) steps.RegisterChange(new FireSimChange(6, SetWater: 3));
        steps.Tick(backend);

        Assert.Equal(!blocked, neighbor.Active);
        Assert.Equal(1, backend.AppliedChanges.Count(c => c.AddAsh == 1));
        Assert.Equal(blocked ? 0 : 4, backend.AppliedChanges.Count(c => c.AddWater == 1));
    }

    [Fact]
    public void RestoringTickDropsAnUnpaidOffer()
    {
        var coordinator = new FireSimStepCoordinator(12, 8);
        var backend = new RecordingBackend();
        coordinator.OfferMist(default, Plume(), _ => Assert.Fail("Replayed an unpaid spray"));
        coordinator.RestoreTick(42);
        coordinator.Tick(backend);
        Assert.Empty(backend.AppliedChanges);
    }
}
