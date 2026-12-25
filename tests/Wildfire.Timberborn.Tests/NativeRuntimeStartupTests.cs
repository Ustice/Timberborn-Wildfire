using System.Runtime.CompilerServices;
using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeRuntimeStartupTests(NativeRuntimeContracts<NativeRuntimeStartupTests> contracts)
    : IClassFixture<NativeRuntimeContracts<NativeRuntimeStartupTests>>
{
    [Fact]
    public void NoImportAllocationsAfterStartup() => contracts.Run(nameof(IdleFrames));

    [Fact]
    public void StartupSampleCountsEveryBlockAndPreservesTheFirstSpelling() => contracts.Run(nameof(ImportNames));

    private static void ImportNames()
    {
        string[] names = ["Pine", "pine", " ", "Birch", "PINE", "oak"];
        Assert.Equal((6, "Birch|oak|Pine"), TimberbornEntityComponentCells.SummarizeNames(names));
        Assert.Equal((0, "none"), TimberbornEntityComponentCells.SummarizeNames([]));
        Assert.Equal((1, "none"), TimberbornEntityComponentCells.SummarizeNames([" "]));

        var many = Enumerable.Range(0, 30).Select(i => $"Block{i:00}").ToArray();
        Assert.Equal((30, string.Join("|", many.Take(16))),
            TimberbornEntityComponentCells.SummarizeNames(many.Reverse()));
    }

    private static void IdleFrames()
    {
        var lifecycle = new TimberbornRuntimeInitialization();
        var runtime = RuntimeHelpers.GetUninitializedObject(typeof(TimberbornFireRuntime));
        var initializer = (TimberbornFireRuntimeInitializer)RuntimeHelpers.GetUninitializedObject(typeof(TimberbornFireRuntimeInitializer));
        NativeSoilFixture.Set(runtime, "<Initialization>k__BackingField", lifecycle);
        NativeSoilFixture.Set(initializer, "_runtime", runtime);
        lifecycle.Load();
        lifecycle.Update(() => new FireGrid(8, 8, 8), () => true, _ => { });

        void Frames()
        {
            for (int i = 0; i < 1024; i++) initializer.UpdateSingleton();
        }
        Frames();
        long start = GC.GetAllocatedBytesForCurrentThread();
        Frames();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(0, allocated);
        Assert.Equal(1, lifecycle.ReadinessChecks);
        Assert.Equal(TimberbornRuntimeInitializationState.Ready, lifecycle.State);
    }
}
