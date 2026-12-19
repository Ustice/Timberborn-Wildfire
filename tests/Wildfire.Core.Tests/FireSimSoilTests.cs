namespace Wildfire.Core.Tests;

public sealed partial class FireSimSnapshotCoordinatorTests
{
    private sealed class SoilBackend(FireSimSnapshot source) : Backend(source), IFireSimSoilWriter
    {
        private readonly uint[] _companion = source.CompanionFields;
        public int Uploads;
        public void UploadSoil(uint[] companions, int start, int count)
        {
            Uploads++;
            Array.Copy(companions, start, _companion, start, count);
            if (FailingStage == "soil") throw new IOException();
        }
    }

    [Fact]
    public void SoilChangesReachTheNextColdPlanAndSaveWithoutLosingOtherMaterialBits()
    {
        var source = Quiet();
        uint tree = (uint)WildfireMaterialClass.Tree | (1u << 22) | 0x5a00u;
        source.CompanionFields[0] = tree;
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new SoilBackend(source) { FailingStage = "simulate" };
        step.StageSettledField(backend, 5);
        var original = step.PeekSettledMaterial(backend, out _, out _, out _)!;
        step.PlanSettledField(backend, s => s.Tick);
        step.RefreshSoil(backend, [new(0, 6)]);
        step.Tick(backend);
        step.StageSettledField(backend, 5);
        var changed = step.PeekSettledMaterial(backend, out _, out _, out _)!;
        Assert.False(changed.SharesPlanesWith(original));
        uint live = step.PlanSettledField(backend, s => s.CompanionFields[0]);
        Assert.True(WildfireMaterialFieldState.Unpack(live).EmitsTaintedSmoke);
        Assert.Equal(tree | (6u << 25), live);
        Assert.Equal(1, backend.Captures);
        Assert.Equal(live, step.CaptureSnapshot(backend).CompanionFields[0]);
        step.PlanSettledField(backend, s => s.Tick);
        step.RefreshSoil(backend, [new(0, 0)]);
        Assert.Equal(tree, step.CaptureSnapshot(backend).CompanionFields[0]);
        Assert.Equal(2, backend.Uploads);
    }

    [Fact]
    public void ActiveFireReplayKeepsTheUpdatedSoilWithoutAnotherReadback()
    {
        var source = ActiveSource();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new ChangedFields(source);
        step.StageSettledField(backend, 5);
        step.PlanSettledField(backend, s => s.Tick);
        step.RefreshSoil(backend, [new(1, 7)]);
        step.Tick(backend);
        step.StageSettledField(backend, 5);
        uint grade = step.PlanSettledField(backend, s => s.CompanionFields[1]);
        Assert.Equal(7u << 25, grade);
        Assert.Equal(source.CompanionFields[1], grade);
        Assert.Equal(1, backend.Captures);
        Assert.Equal(1, backend.Patches);
    }

    [Fact]
    public void InvalidSoilBatchWritesNothingAndInterruptedUploadStopsTheStep()
    {
        var source = Quiet();
        var step = new FireSimStepCoordinator(source, 2);
        var backend = new SoilBackend(source) { FailingStage = "soil" };
        step.StageSettledField(backend, 5);
        step.PlanSettledField(backend, s => s.Tick);
        Assert.Throws<ArgumentException>(() => step.RefreshSoil(backend, [new(0, 3), new(1, 8)]));
        Assert.Throws<ArgumentException>(() => step.RefreshSoil(backend, [new(1, 1), new(0, 2)]));
        Assert.Equal(0, backend.Uploads);
        Assert.Throws<IOException>(() => step.RefreshSoil(backend, [new(0, 3)]));
        Assert.Throws<InvalidOperationException>(() => step.Tick(backend));
    }
}
