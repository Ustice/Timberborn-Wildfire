using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;
using F = Wildfire.Timberborn.Tests.OwnedConsequenceBatchTests.Fixture;

namespace Wildfire.Timberborn.Tests;

public sealed class OwnedRuntimeStepDeliveryTests
{
    private static readonly Guid Tree = new("00000000-0000-0000-0000-000000000001");

    [Theory]
    [InlineData(nameof(PaidWaterStepAndConsequencesShareSaveExclusion))]
    [InlineData(nameof(DeferredAndNotAppliedStepsRemainRetryable))]
    [InlineData(nameof(FailedCompletedStepsCannotSaveOrReplay))]
    [InlineData(nameof(DeliveryFailureCannotMasqueradeAsNotApplied))]
    [InlineData(nameof(WrongGuardAndMissingDispatchRejectBeforeStep))]
    public void RuntimeDeliveryContract(string method)
    {
        using var native = new NativeManagedTestContext();
        native.LoadMod();
        var assembly = native.LoadFromAssemblyPath(typeof(OwnedRuntimeStepDeliveryTests).Assembly.Location);
        assembly.GetType(typeof(OwnedRuntimeStepDeliveryTests).FullName!)!
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
    }

    private static void PaidWaterStepAndConsequencesShareSaveExclusion()
    {
        var f = new F(); var resources = new NativeResourceCoordinator();
        var consumer = new TimberbornOwnedDeltaConsumer(f.Registry, f.Damage, f.Effects, resources, f.Registrations);
        var simulator = new Simulator(new([f.Delta(Tree, 15)], 9));
        resources.Attach(simulator);
        void CheckExcluded()
        {
            Assert.Throws<InvalidOperationException>(resources.ThrowIfSaveUnsafe);
            Assert.Throws<InvalidOperationException>(() => consumer.CaptureHistory());
            Assert.Throws<InvalidOperationException>(() => consumer.ConsumeRuntimeStep(() => null, resources));
            Assert.Throws<InvalidOperationException>(() => resources.TransferInventory(() => { }));
        }
        var water = new Water(CheckExcluded); resources.Register(water);
        f.Native.AfterTree = () => { CheckExcluded(); Assert.Equal(1, water.Commits); };
        resources.ExcludeSavesDuringDispatch(() =>
        {
            var delivered = consumer.ConsumeRuntimeStep(() => resources.Tick(), resources)!.Value;
            Assert.Equal(9u, delivered.Step.Tick);
            Assert.Equal(1, delivered.Consequences.Damage.DamageAppliedTargetCount);
            Assert.Throws<InvalidOperationException>(resources.ThrowIfSaveUnsafe);
        });
        Assert.Equal(1, water.Commits); Assert.Equal(1, simulator.Steps);
        Assert.Equal(1, f.Native.DamagePasses); Assert.False(resources.IsIndeterminate);
        resources.ThrowIfSaveUnsafe(); Assert.NotNull(consumer.CaptureHistory());
    }

    private static void DeferredAndNotAppliedStepsRemainRetryable()
    {
        var f = new F(); var resources = new NativeResourceCoordinator();
        var consumer = new TimberbornOwnedDeltaConsumer(f.Registry, f.Damage, f.Effects, resources, f.Registrations);
        var failure = new FireSimStepInputException(FireSimStepInputOutcome.NotApplied, new Exception("upload"));
        resources.ExcludeSavesDuringDispatch(() =>
        {
            Assert.Null(consumer.ConsumeRuntimeStep(() => null, resources));
            Assert.Same(failure, Assert.Throws<FireSimStepInputException>(() =>
                consumer.ConsumeRuntimeStep(() => throw failure, resources)));
            Assert.Equal(0, f.Native.DamagePasses);
            Assert.NotNull(consumer.ConsumeRuntimeStep(() => new([f.Delta(Tree, 1)], 1), resources));
        });
        resources.ThrowIfSaveUnsafe(); Assert.Equal(1, f.Native.DamagePasses);
    }

    private static void FailedCompletedStepsCannotSaveOrReplay()
    {
        foreach (var outcome in new[] { FireSimStepInputOutcome.Committed, FireSimStepInputOutcome.Indeterminate })
        {
            var f = new F(); var resources = new NativeResourceCoordinator();
            var consumer = new TimberbornOwnedDeltaConsumer(f.Registry, f.Damage, f.Effects, resources, f.Registrations);
            var failure = new FireSimStepInputException(outcome, new Exception("listener"));
            resources.Attach(new Simulator(new([], 1)) { AfterCommit = () => throw failure });
            var water = new Water(() => { }); resources.Register(water);
            Assert.Same(failure, Assert.Throws<FireSimStepInputException>(() => resources.ExcludeSavesDuringDispatch(() =>
                consumer.ConsumeRuntimeStep(() => resources.Tick(), resources))));
            Assert.Equal(1, water.Commits); Assert.Equal(0, f.Native.DamagePasses);
            Assert.True(resources.IsIndeterminate); Assert.Throws<InvalidOperationException>(resources.ThrowIfSaveUnsafe);
            Assert.Throws<InvalidOperationException>(() => consumer.ConsumeRuntimeStep(() => null, resources));
        }
    }

    private static void DeliveryFailureCannotMasqueradeAsNotApplied()
    {
        var f = new F(); var resources = new NativeResourceCoordinator();
        var consumer = new TimberbornOwnedDeltaConsumer(f.Registry, f.Damage, f.Effects, resources, f.Registrations);
        var failure = new FireSimStepInputException(FireSimStepInputOutcome.NotApplied, new Exception("tree mutation"));
        f.Native.AfterTree = () => throw failure;
        Assert.Same(failure, Assert.Throws<FireSimStepInputException>(() => resources.ExcludeSavesDuringDispatch(() =>
            consumer.ConsumeRuntimeStep(() => new([f.Delta(Tree, 15)], 1), resources))));
        Assert.Equal(1, f.Native.TreeMutations); Assert.True(resources.IsIndeterminate);
    }

    private static void WrongGuardAndMissingDispatchRejectBeforeStep()
    {
        var f = new F(); var resources = new NativeResourceCoordinator(); int calls = 0;
        var consumer = new TimberbornOwnedDeltaConsumer(f.Registry, f.Damage, f.Effects, resources, f.Registrations);
        GpuFireStepResult? Step() { calls++; return null; }
        Assert.Throws<InvalidOperationException>(() => consumer.ConsumeRuntimeStep(Step, resources));
        resources.ExcludeSavesDuringDispatch(() =>
        {
            Assert.Throws<InvalidOperationException>(() => f.Consumer.ConsumeRuntimeStep(Step, resources));
            resources.TransferInventory(() => Assert.Throws<InvalidOperationException>(() => consumer.ConsumeRuntimeStep(Step, resources)));
        });
        Assert.Equal(0, calls); resources.ThrowIfSaveUnsafe();
    }

    private sealed class Water(Action duringCommit) : INativeWaterApplicationProducer
    {
        internal int Commits;
        public bool TryPrepareApplication(out FireSimChange input, out Action commit)
        {
            input = new(0, AddWater: 3);
            commit = () => { duringCommit(); Commits++; };
            return Commits == 0;
        }
    }

    private sealed class Simulator(GpuFireStepResult result) : IFireSimAshCollectionSimulator
    {
        internal int Steps;
        internal Action? AfterCommit;
        public int Width => 4;
        public int Height => 2;
        public int Depth => 1;
        public GpuFireStepResult Tick() { Steps++; return result; }
        public GpuFireStepResult? TryTickWithInput(FireSimChange input, Action commitInput)
        { Steps++; commitInput(); AfterCommit?.Invoke(); return result; }
        public GpuFireStepResult? TryCollectAsh(FireSimAshCollectionInput input, Action<FireSimAshCollectionReceipt> commit) => throw new NotSupportedException();
        public void RegisterChange(FireSimChange change) => throw new NotSupportedException();
        public IDisposable Subscribe(IFireSimListener listener) => throw new NotSupportedException();
    }
}
