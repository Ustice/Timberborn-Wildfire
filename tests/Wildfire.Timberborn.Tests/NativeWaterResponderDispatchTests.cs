using System.Reflection;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Tests;

// Coordinator contract tests; supplied producers and simulator do not prove an actual actor trip or GPU step.
public sealed class NativeWaterResponderDispatchTests
{
    [Fact]
    public void DifferentRespondersShareOneGuardedApplicationPath() => RunNative(nameof(DifferentRespondersShareOneGuardedApplicationPathCase));

    private static void DifferentRespondersShareOneGuardedApplicationPathCase()
    {
        var coordinator = new NativeResourceCoordinator();
        var simulator = new Simulator();
        coordinator.Attach(simulator);
        var first = new Responder(2, () => Assert.Throws<InvalidOperationException>(coordinator.ThrowIfSaveUnsafe));
        var second = new Responder(7, () => Assert.Throws<InvalidOperationException>(coordinator.ThrowIfSaveUnsafe));
        coordinator.Register(first);
        coordinator.Register(second);

        coordinator.Tick();
        Assert.Equal(1, first.Commits);
        Assert.Equal(0, second.Commits);
        coordinator.Tick();
        Assert.Equal(new[] { 2, 7 }, simulator.Accepted.Select(input => input.CellIndex));
        Assert.All(simulator.Accepted, input => Assert.Equal((byte?)3, input.AddWater));
        Assert.Equal(1, first.Commits);
        Assert.Equal(1, second.Commits);
        Assert.Equal(0, simulator.OrdinaryTicks);
        coordinator.ThrowIfSaveUnsafe();
    }

    [Fact]
    public void FullQueueRetainsBothIntentsAndDoesNotTryAnotherResponder() => RunNative(nameof(FullQueueRetainsBothIntentsAndDoesNotTryAnotherResponderCase));

    private static void FullQueueRetainsBothIntentsAndDoesNotTryAnotherResponderCase()
    {
        var coordinator = new NativeResourceCoordinator();
        var simulator = new Simulator { Reject = true };
        coordinator.Attach(simulator);
        var first = new Responder(2);
        var second = new Responder(7);
        coordinator.Register(first);
        coordinator.Register(second);

        coordinator.Tick();
        Assert.Equal(1, first.Preparations);
        Assert.Equal(0, second.Preparations);
        Assert.Equal(0, first.Commits + second.Commits);
        Assert.Equal(1, simulator.OrdinaryTicks);
        Assert.Empty(simulator.Accepted);
        simulator.Reject = false;
        coordinator.Tick();
        Assert.Equal(1, first.Commits);
        Assert.Equal(0, second.Commits);
        Assert.Equal(2, Assert.Single(simulator.Accepted).CellIndex);
    }

    [Fact]
    public void RemovedResponderCannotApplyItsPendingIntent() => RunNative(nameof(RemovedResponderCannotApplyItsPendingIntentCase));

    private static void RemovedResponderCannotApplyItsPendingIntentCase()
    {
        var coordinator = new NativeResourceCoordinator();
        var simulator = new Simulator();
        coordinator.Attach(simulator);
        var removed = new Responder(2);
        var retained = new Responder(7);
        coordinator.Register(removed);
        coordinator.Register(retained);
        coordinator.Unregister(removed);

        coordinator.Tick();
        Assert.Equal(0, removed.Preparations);
        Assert.Equal(0, removed.Commits);
        Assert.Equal(1, retained.Commits);
        Assert.Equal(7, Assert.Single(simulator.Accepted).CellIndex);
    }

    [Fact]
    public void NativeCollectionIsSeparateFromGpuApplicationAndOwnsItsTransferGuard() =>
        RunNative(nameof(NativeCollectionCase));

    private static void NativeCollectionCase()
    {
        var coordinator = new NativeResourceCoordinator();
        var simulator = new Simulator();
        coordinator.Attach(simulator);
        int collections = 0;
        var collector = new Collector(() => coordinator.TransferInventory(() =>
        {
            Assert.Throws<InvalidOperationException>(coordinator.ThrowIfSaveUnsafe);
            collections++;
        }));
        coordinator.Register(collector);
        coordinator.CollectNaturalWater();
        Assert.Equal(1, collections);
        Assert.Empty(simulator.Accepted);
        Assert.Equal(0, simulator.OrdinaryTicks);
        Assert.Equal(0, collector.Application.Commits);
        coordinator.ThrowIfSaveUnsafe();
        coordinator.Tick();
        Assert.Equal(1, collector.Application.Commits);
        Assert.Equal(1, collections);
        coordinator.Unregister(collector);
        coordinator.CollectNaturalWater();
        Assert.Equal(1, collections);
    }

    [Fact]
    public void ChangesDuringWaterCreditTakeEffectOnTheNextPass() =>
        RunNative(nameof(ChangingCrewCase));

    private static void ChangingCrewCase()
    {
        var coordinator = new NativeResourceCoordinator();
        var calls = new List<string>();
        var second = new Collector(() => calls.Add("second"));
        var replacement = new Collector(() => calls.Add("replacement"));
        var first = new Collector(() =>
        {
            calls.Add("first");
            if (calls.Count != 1) return;
            coordinator.Unregister(second);
            coordinator.Register(replacement);
        });
        coordinator.Register(first);
        coordinator.Register(second);
        coordinator.CollectNaturalWater();
        Assert.Equal(["first", "second"], calls);
        coordinator.CollectNaturalWater();
        Assert.Equal(["first", "second", "first", "replacement"], calls);
    }

    [Fact]
    public void IdleResourceChecksDoNotAllocatePerAdult() =>
        RunNative(nameof(IdleResourceCase));

    private static void IdleResourceCase()
    {
        var coordinator = new NativeResourceCoordinator();
        var simulator = new Simulator();
        coordinator.Attach(simulator);
        long Sample()
        {
            // Warm up registration snapshots and measure only steady-state polling.
            void Poll() { coordinator.CollectNaturalWater(); coordinator.Tick(); }
            for (int i = 0; i < 8; i++) Poll();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 32; i++) Poll();
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }

        long empty = Sample();
        // All four components decorate AdultSpec. Their idle paths should
        // return before touching navigation, inventory or Unity state.
        var type = typeof(NativeResourceCoordinator);
        var registrations = type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(method => method.Name == "Register").ToArray();
        foreach (string component in new[] { "Ash.AshHarvestExecutor", "Fertilizer.FertilizerExecutor",
            "FireResponse.WardenExecutor", "FireBell.BorrowedDutyExecutor" })
        {
            var actor = type.Assembly.GetType("Wildfire.Timberborn." + component, true)!;
            var constructor = Assert.Single(actor.GetConstructors());
            var arguments = new object?[constructor.GetParameters().Length];
            var register = registrations.Single(method => method.GetParameters()[0].ParameterType.IsAssignableFrom(actor));
            for (int i = 0; i < 128; i++)
                register.Invoke(coordinator, [constructor.Invoke(arguments)]);
        }

        long populated = Sample();
        Assert.Equal(80, simulator.OrdinaryTicks);
        // Allow fixed runtime noise. Even one extra reference per adult per
        // pass would cost 32 KiB on a 64-bit runtime.
        Assert.True(populated <= empty + 8192, $"Idle polls allocated {populated} bytes vs {empty} without workers.");
    }

    private sealed class Collector(Action collect) : INativeWaterApplicationProducer, INativeNaturalWaterCollector
    {
        internal Responder Application { get; } = new(7);
        public void TryCollectPendingWater() => collect();
        public bool TryPrepareApplication(out FireSimChange input, out Action commit) =>
            Application.TryPrepareApplication(out input, out commit);
    }

    private static void RunNative(string method)
    {
        using var native = new NativeManagedTestContext();
        native.LoadMod();
        // Run the typed case inside the existing native resolver; do not add game assemblies to the default test context.
        var assembly = native.LoadFromAssemblyPath(typeof(NativeWaterResponderDispatchTests).Assembly.Location);
        assembly.GetType(typeof(NativeWaterResponderDispatchTests).FullName!)!
            .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
    }

    private sealed class Responder(int cell, Action? observeCommit = null) : INativeWaterApplicationProducer
    {
        public int Preparations { get; private set; }
        public int Commits { get; private set; }
        public bool TryPrepareApplication(out FireSimChange input, out Action commit)
        {
            Preparations++;
            input = new(cell, AddWater: 3);
            commit = () => { observeCommit?.Invoke(); Commits++; };
            return Commits == 0;
        }
    }

    private sealed class Simulator : IFireSimAshCollectionSimulator
    {
        public bool Reject { get; set; }
        public int OrdinaryTicks { get; private set; }
        public List<FireSimChange> Accepted { get; } = [];
        public int Width => 8;
        public int Height => 1;
        public int Depth => 1;
        public GpuFireStepResult Tick() { OrdinaryTicks++; return new([], 1); }
        public GpuFireStepResult? TryTickWithInput(FireSimChange input, Action commitInput)
        {
            if (Reject) return null;
            commitInput();
            Accepted.Add(input);
            return new([], 1);
        }
        public GpuFireStepResult? TryCollectAsh(FireSimAshCollectionInput input, Action<FireSimAshCollectionReceipt> commit) =>
            throw new NotSupportedException();
        public void RegisterChange(FireSimChange change) => throw new NotSupportedException();
        public IDisposable Subscribe(IFireSimListener listener) => throw new NotSupportedException();
    }
}
