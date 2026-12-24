using System.Reflection;

namespace Wildfire.Timberborn.Tests;

public sealed class FertilizerRecoveryOrderTests
{
    [Theory]
    [InlineData("CriticalNeederRootBehavior")]
    [InlineData("StrandedRootBehavior")]
    [InlineData("FertilizerRecoveryRoot")]
    public void InstalledSequenceDrivesActualNativeArbitrationBeforeWork(string winner)
    {
        using var inventory = new NativeFertilizerSatchelFixture();
        inventory.Give(inventory.Inventory);
        using var f = new NativeAdultRecoveryFixture();
        f.PostInitialize();
        var trace = new List<string>();
        bool Loaded() => (bool)inventory.Mod("FertilizerRecoveryRoot").GetMethod("HasDepositRequest",
            BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [inventory.Inventory])!;
        Assert.Equal(winner, f.Arbitrate(name => name == winner ||
            name == "FertilizerRecoveryRoot" && Loaded() || name == "WorkerRootBehavior", trace));
        Assert.DoesNotContain("WorkerRootBehavior", trace);
        if (winner != "FertilizerRecoveryRoot") Assert.DoesNotContain("FertilizerRecoveryRoot", trace);
        Assert.Equal(1, inventory.Quantity(inventory.Inventory));
    }

    [Fact]
    public void EmptySatchelSkipsOrderAndClockUntilStockNeedsReturning()
    {
        using var stock = new NativeFertilizerSatchelFixture(NativeManagedTestContext.ProxyContracts);
        int reads = 0;
        using var adult = new NativeAdultRecoveryFixture(() => ++reads);
        NativeFertilizerSatchelFixture.Set(adult.Recovery, "_satchel", stock.Satchel);
        adult.PostInitialize();
        void ExpectRelease()
        {
            var decision = stock.Call(adult.Recovery, "Decide", new object?[] { null })!;
            Assert.True(stock.Get(decision, "ShouldReleaseNow") is true);
        }

        ExpectRelease();
        Assert.Equal(0, reads);

        // A foreign change during ordinary work must still block the first real return.
        adult.Order.Remove(adult.Stranded);
        int version = adult.Version;
        ExpectRelease();
        Assert.Null(adult.UnsupportedReason);
        stock.Give(stock.Inventory);
        ExpectRelease();
        Assert.Contains("ordered adult roots", adult.UnsupportedReason);
        Assert.Equal(0, reads);
        Assert.Equal(version, adult.Version);
        Assert.Equal(1, stock.Quantity(stock.Inventory));
    }

    [Fact]
    public void RecoveryDeclineLetsOrdinaryWorkProceedAndNoReturnFlagBypassesUrgentRoots()
    {
        using var f = new NativeAdultRecoveryFixture(); f.PostInitialize();
        var trace = new List<string>();
        Assert.Equal("WorkerRootBehavior", f.Arbitrate(name => name == "WorkerRootBehavior", trace));
        Assert.True(trace.IndexOf("FertilizerRecoveryRoot") < trace.IndexOf("WorkerRootBehavior"));
        trace.Clear();
        Assert.Equal("CriticalNeederRootBehavior", f.Arbitrate(name => name is "CriticalNeederRootBehavior" or "FertilizerRecoveryRoot", trace));
        Assert.DoesNotContain("FertilizerRecoveryRoot", trace);
    }

    [Fact]
    public void PostInitializeInsertsAfterUrgentRootsBeforeWorkAndPreservesForeignEntriesWithoutRepeatedMutation()
    {
        using var f = new NativeAdultRecoveryFixture();
        var original = f.Order.Cast<object>().ToArray();
        f.PostInitialize();
        Assert.True(f.Ready);
        Assert.Equal(original, f.Order.Cast<object>().Where(root => !ReferenceEquals(root, f.Recovery)));
        int recovery = f.Order.IndexOf(f.Recovery);
        Assert.Equal("Timberborn.WorkSystem.WorkerRootBehavior", f.Order[recovery + 1]!.GetType().FullName);
        Assert.True(f.Order.IndexOf(f.Stranded) < recovery);
        Assert.True(f.Order.IndexOf(f.Critical) < f.Order.IndexOf(f.Stranded));
        int version = f.Version;
        f.PostInitialize();
        Assert.True(f.Ready);
        Assert.Equal(version, f.Version);
        // Later foreign list changes cannot leave new pickup admission reporting ready.
        f.Order.Remove(f.Stranded);
        Assert.False(f.Ready);
        Assert.DoesNotContain(f.Order.Cast<object>(), root => ReferenceEquals(root, f.Stranded));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("reordered")]
    [InlineData("foreignRecovery")]
    public void UnsupportedOrderDoesNotAppendOrRewriteExistingRoots(string kind)
    {
        using var f = new NativeAdultRecoveryFixture();
        if (kind == "missing") f.Order.Remove(f.Critical);
        if (kind == "duplicate") f.Order.Add(f.Critical);
        if (kind == "reordered") { f.Order.Remove(f.Stranded); f.Order.Insert(0, f.Stranded); }
        if (kind == "foreignRecovery") f.Order.Add(Activator.CreateInstance(f.Recovery.GetType(), new object?[] { null }));
        var before = f.Order.Cast<object>().ToArray();
        f.PostInitialize();
        Assert.False(f.Ready);
        Assert.False(string.IsNullOrEmpty(f.UnsupportedReason));
        Assert.Equal(before, f.Order.Cast<object>());
    }

    [Fact]
    public void RealLoadedNativeInventoryRecreatesOnlyDepositRequestAfterSaveWithoutEmployerOrApplicationIntent()
    {
        using var f = new NativeFertilizerSatchelFixture();
        bool Request(object inventory) => (bool)f.Mod("FertilizerRecoveryRoot")
            .GetMethod("HasDepositRequest", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [inventory])!;
        Assert.False(Request(f.Inventory));
        f.Give(f.Inventory);
        Assert.True(Request(f.Inventory));
        var restored = f.SaveLoadInventory();
        f.Call(restored, "Enable");
        Assert.True(Request(restored)); // No Worker, employer or old target was created in this fixture.
        f.Call(restored, "ReserveStock", f.Amount());
        Assert.False(Request(restored));
        f.Call(restored, "UnreserveStock", f.Amount());
        f.Call(restored, "Disable");
        Assert.False(Request(restored));
        f.Call(restored, "Enable");
        f.Transfer(() => Assert.True(f.Move(restored, f.Source)));
        Assert.False(Request(restored));
        Assert.Equal(1, f.Quantity(f.Source));
        Assert.Equal(0, f.Consumption);
        Assert.Equal(0, f.Production);
    }

    [Fact]
    public void NativeRecoveryRequestRejectsMalformedCargoWithoutCreatingAnyReceipt()
    {
        using var f = new NativeFertilizerSatchelFixture();
        f.Give(f.Inventory, 2);
        Assert.Throws<TargetInvocationException>(() => f.Mod("FertilizerRecoveryRoot")
            .GetMethod("HasDepositRequest", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [f.Inventory]));
        Assert.Equal(2, f.Quantity(f.Inventory));
        Assert.False(f.Poisoned); // Read-only invalid request, no native transfer happened.
    }
}
