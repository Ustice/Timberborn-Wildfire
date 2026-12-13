using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeWardenNaturalFillTests
{
    [Fact]
    public void CreditedCleanWaterRemainsCollectibleAfterItsNativeColumnDries()
    {
        using var f = new F(); f.AttachNativeMap(depth: 0);
        f.Credited(.280022532f, 0);
        Assert.False((bool)f.Native.Get(f.Input, "IsUnderwater")!);
        object?[] capture = [f.Input, f.CreditService, null];
        Assert.True((bool)f.Native.Call(f.Contract, "TryCaptureCleanIntake", capture)!);
        var intake = capture[2]!;
        void Validate() => Assert.True((bool)f.Native.Call(f.Contract, "MatchesCleanIntake", intake, f.CreditService)!);
        Assert.Equal("Filled", f.Fill(validate: Validate));
        Validate(); // Debiting the last full quantum must not invalidate its completed transaction.
        Assert.Equal((.280022532f - f.Quantum, 0f), f.Buffer);
        Assert.Equal(1, f.Native.Quantity(f.Native.Source)); Assert.Equal(0, f.Pending);
        object?[] second = [f.Input, f.CreditService, null];
        Assert.False((bool)f.Native.Call(f.Contract, "TryCaptureCleanIntake", second)!);
        Assert.False(f.Native.Poisoned);
    }

    [Theory]
    [InlineData(0f, 0f, 0f, false)]
    [InlineData(0f, 0f, .19999999f, false)]
    [InlineData(1f, 0f, 0f, true)]
    [InlineData(1f, .5f, .4f, false)]
    public void NativeIntakeAdmissionStillRequiresCollectibleCreditOrCleanRiver(float depth, float contamination, float credit, bool expected)
    {
        using var f = new F(); f.AttachNativeMap(depth, contamination); f.Credited(credit, 0);
        object?[] capture = [f.Input, f.CreditService, null];
        Assert.Equal(expected, f.Native.Call(f.Contract, "TryCaptureCleanIntake", capture));
        Assert.Equal((credit, 0f), f.Buffer); Assert.Equal(0, f.Pending);
    }
    [Fact]
    public void ActualConverterAndNativeProducedAccountingConsumeOnlyCleanQuantum()
    {
        using var f = new F();
        Assert.Equal(.2f, f.Quantum);
        f.Credited(.4f, .125f);
        int commits = 0;
        Assert.Equal("Filled", f.Fill(commit: () => { commits++; f.RequireSaveExcluded(); }));
        Assert.Equal((.4f - f.Quantum, .125f), f.Buffer);
        Assert.Equal(1, f.Native.Quantity(f.Native.Source)); Assert.Equal(1, commits);
        Assert.Equal(1, f.Native.Call(f.Native.Balance, "GetProduction", "Water"));
        Assert.Equal(0, f.Native.Call(f.Native.Balance, "GetConsumption", "Water"));
        Assert.Equal(0, f.Pending);
        Assert.Equal("Unavailable", f.Fill()); Assert.Equal(1, commits);
        Assert.False(f.Native.Poisoned);
    }
    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(.695f, .19999999f)]
    [InlineData(.9f, .1f)]
    [InlineData(.2f, 0f)]
    [InlineData(4f, .19999999f)]
    [InlineData(16f, .125f)]
    [InlineData(25f, .19999999f)]
    public void OneWithdrawalCoversOnlyTheMissingWaterAtNativeColumnPrecision(float depth, float clean)
    {
        using var f = new F(); f.AttachNativeMap(depth); f.Credited(clean, .125f);
        Assert.Equal("AwaitingCredit", f.Fill(commit: () => throw new Exception("not committed")));
        Assert.Equal((clean, .125f), f.Buffer);
        Assert.Equal(0, f.Native.Quantity(f.Native.Source)); Assert.Equal(1, f.Pending);
        var change = ((IList)NativeShorelineWaterFixture.Get(f.Changes, "_waterChanges")!)[0]!;
        float request = -(float)f.Native.Get(change, "DepthChange")!;
        Assert.InRange(request, f.Quantum - clean, f.Quantum - clean + .000005f);

        // Route the captured request through the installed removal task on its own finite column.
        using var water = new NativeWaterRemovalTaskFixture(depth);
        water.Remove(request);
        var receipt = water.Complete();
        f.Credited(receipt.Clean, receipt.Dirty);
        Assert.Equal("Filled", f.Fill());
        Assert.Equal(1, f.Native.Quantity(f.Native.Source));
        Assert.InRange(f.Buffer.Item1, 0, .000005f);
        Assert.Equal(.125f, f.Buffer.Item2);
        Assert.InRange(MathF.Abs(depth + clean - (water.Depth + f.Quantum + f.Buffer.Item1)), 0, .000005f);
        Assert.False(f.Native.Poisoned);
    }
    [Theory]
    [InlineData("full")]
    [InlineData("disabled")]
    [InlineData("capacity")]
    [InlineData("foreign")]
    public void UnavailableBucketNeverDemandsOrDebits(string state)
    {
        using var f = new F(); f.Credited(.4f, .125f);
        if (state == "full") f.Native.Give(f.Native.Source);
        if (state == "disabled") f.Native.Call(f.Native.Source, "Disable");
        if (state == "capacity") f.Native.Call(f.Native.Source, "ReserveCapacity", f.Native.Amount());
        if (state == "foreign") f.Native.Call(NativeShorelineWaterFixture.Get(f.Native.Source, "_storage")!, "Add", f.Native.Amount("FertileAsh"));
        Assert.Equal("Unavailable", f.Fill());
        Assert.Equal((.4f, .125f), f.Buffer); Assert.Equal(0, f.Pending); Assert.False(f.Native.Poisoned);
    }
    [Theory]
    [InlineData("InventoryChanged", 0)]
    [InlineData("InventoryStockChanged", 1)]
    public void ActualNativeCallbackFailureDoesNotInventCompletedProduction(string eventName, int recorded)
    {
        using var f = new F(); f.Credited(.2f, .125f); var cause = new IOException(eventName);
        f.Native.On(f.Native.Source, eventName, () => throw cause);
        var error = Assert.Throws<TargetInvocationException>(() => f.Fill());
        Assert.Same(cause, error.GetBaseException()); Assert.Equal((0f, .125f), f.Buffer);
        Assert.Equal(1, f.Native.Quantity(f.Native.Source));
        Assert.Equal(recorded, f.Native.Call(f.Native.Balance, "GetProduction", "Water"));
        Assert.True(f.Native.Poisoned); Assert.Throws<TargetInvocationException>(() => f.Fill());
    }
    [Theory]
    [InlineData("phase")]
    [InlineData("buffer")]
    [InlineData("stock")]
    public void CommitFailureOrDriftPoisonsWithoutRefund(string change)
    {
        using var f = new F(); f.Credited(.2f, .125f);
        Assert.Throws<TargetInvocationException>(() => f.Fill(commit: () =>
        {
            if (change == "phase") throw new IOException("phase failed");
            if (change == "buffer") f.Native.Call(f.Input, "AddWater", .2f, 0f);
            if (change == "stock") f.Native.Call(f.Native.Source, "TakeExisting", f.Native.Amount());
        }));
        Assert.True(f.Native.Poisoned);
        Assert.Equal(1, f.Native.Call(f.Native.Balance, "GetProduction", "Water"));
        Assert.Throws<TargetInvocationException>(() => f.Native.Call(f.Native.Resources, "ThrowIfSaveUnsafe"));
    }
    [Fact]
    public void PhaseSensitiveValidationEndsBeforeLoadedCommit()
    {
        using var f = new F(); f.Credited(.2f, 0);
        string phase = "AwaitingCredit"; int validations = 0;
        Assert.Equal("Filled", f.Fill(validate: () =>
        {
            Assert.Equal("AwaitingCredit", phase); validations++; f.RequireSaveExcluded();
        }, commit: () => phase = "ApproachingFire"));
        Assert.Equal(2, validations); Assert.Equal("ApproachingFire", phase);
        Assert.False(f.Native.Poisoned);
    }
    [Fact]
    public void TwoPrivateBucketsCannotSpendTheSameCreditedQuantum()
    {
        using var f = new F(); f.Credited(.2f, .125f);
        var second = f.Native.Call(f.Native, "Inventory", 1, "Wildfire.WardenEquipment", false)!;
        Assert.Equal("Filled", f.Fill());
        Assert.Equal("AwaitingCredit", f.Fill(inventory: second));
        Assert.Equal((0f, .125f), f.Buffer);
        Assert.Equal(1, f.Native.Quantity(f.Native.Source)); Assert.Equal(0, f.Native.Quantity(second));
        Assert.Equal(1, f.Pending); Assert.False(f.Native.Poisoned);
    }
    [Theory]
    [InlineData("disabled")]
    [InlineData("reserved")]
    [InlineData("owner")]
    public void ProducedCallbackDriftCannotCommitLoadedPhase(string change)
    {
        using var f = new F(); f.Credited(.2f, .125f); bool owner = true; int commits = 0;
        f.Native.On(f.Native.Source, "InventoryChanged", () =>
        {
            if (change == "disabled") f.Native.Call(f.Native.Source, "Disable");
            if (change == "reserved") f.Native.Call(f.Native.Source, "ReserveStock", f.Native.Amount());
            if (change == "owner") owner = false;
        });
        Assert.Throws<TargetInvocationException>(() => f.Fill(
            validate: () => { if (!owner) throw new InvalidOperationException("caller lost ownership"); }, commit: () => commits++));
        Assert.Equal(0, commits); Assert.True(f.Native.Poisoned);
        Assert.Equal((0f, .125f), f.Buffer); Assert.Equal(1, f.Native.Quantity(f.Native.Source));
    }
    [Fact]
    public void RequiredCallbacksRejectBeforeNativeUnityReadAndMissingMapCannotBeAdmitted()
    {
        using var f = new F();
        foreach (var args in new object?[][] { [null, null, (Action)(() => { })], [null, (Action)(() => { }), null] })
            Assert.IsType<ArgumentNullException>(Assert.Throws<TargetInvocationException>(() => f.Native.Call(f.Native.Equipment, "TryFillFromNaturalSource", args)).InnerException);
        var method = f.Contract.GetType().GetMethod("TryCaptureCleanIntake", NativeWardenReturnFixture.Flags)!;
        object?[] capture = [f.Input, f.CreditService, null];
        Assert.False((bool)method.Invoke(f.Contract, capture)!);
        Assert.Equal(0, f.Pending); Assert.False(f.Native.Poisoned);
    }

    private sealed class F : IDisposable
    {
        internal readonly NativeWardenReturnFixture Native = new();
        internal readonly object Input, Changes, CreditService, Contract;
        internal F()
        {
            Contract = Activator.CreateInstance(Native.Mod("Compatibility.TimberbornWaterCreditContract"), true)!;
            Changes = Native.New("Timberborn.WaterSystem.WaterChangeService");
            CreditService = Native.New("Timberborn.WaterBuildings.WaterInputService", Changes);
            var service = Native.New("Timberborn.WaterSystem.WaterService", null, Changes, null, null);
            Input = Native.New("Timberborn.WaterBuildings.WaterInput", service, null, CreditService);
            var fixedInput = RuntimeHelpers.GetUninitializedObject(Native.T("Timberborn.WaterBuildings.WaterInputFixedCoordinates"));
            NativeWardenReturnFixture.Set(fixedInput, "<Coordinates>k__BackingField", Native.New("UnityEngine.Vector3Int", 1, 2, 3));
            NativeWardenReturnFixture.Set(Input, "_inputCoordinates", fixedInput);
        }
        internal void AttachNativeMap(float depth, float contamination = 0)
        {
            var size = Native.New("Timberborn.MapStateSystem.MapSize", null, null);
            NativeWardenReturnFixture.Set(size, "<TerrainSize>k__BackingField", Native.New("UnityEngine.Vector3Int", 4, 4, 8));
            var index = Native.New("Timberborn.MapIndexSystem.MapIndexService", size);
            Native.Call(index, "Load");
            var terrain = Native.New("Timberborn.TerrainSystem.TerrainService", size, null, null, index);
            var retriever = Native.New("Timberborn.WaterSystem.WaterColumnRetriever");
            var map = Native.New("Timberborn.WaterSystem.ThreadSafeWaterMap", index, terrain, retriever, null, null);
            var column = Native.New("Timberborn.WaterSystem.ReadOnlyWaterColumn");
            NativeWardenReturnFixture.Set(column, "<Floor>k__BackingField", (byte)3);
            NativeWardenReturnFixture.Set(column, "<Ceiling>k__BackingField", byte.MaxValue);
            NativeWardenReturnFixture.Set(column, "<WaterDepth>k__BackingField", depth);
            NativeWardenReturnFixture.Set(column, "<Contamination>k__BackingField", contamination);
            int count = (int)Native.Get(index, "VerticalStride")!;
            var columns = Array.CreateInstance(column.GetType(), count);
            for (int i = 0; i < count; i++) columns.SetValue(column, i);
            NativeWardenReturnFixture.Set(map, "_verticalStride", count);
            NativeWardenReturnFixture.Set(map, "_threadSafeColumnCounts", Enumerable.Repeat((byte)1, count).ToArray());
            NativeWardenReturnFixture.Set(map, "_threadSafeWaterColumns", columns);
            NativeWardenReturnFixture.Set(Input, "_threadSafeWaterMap", map);
        }
        // Explicit already-credited precondition for this arithmetic seam; no fake receipt dictionary or fluid-production claim.
        internal void Credited(float clean, float dirty) => Native.Call(Input, "AddWater", clean, dirty);
        internal float Quantum => (float)Native.Get(Contract, "WaterUnit")!;
        internal (float, float) Buffer => ((float, float))Native.Call(Contract, "Buffer", Input)!;
        internal int Pending => ((IList)NativeShorelineWaterFixture.Get(Changes, "_waterChanges")!).Count;
        internal string Fill(Action? validate = null, Action? commit = null, object? inventory = null)
        {
            if (NativeShorelineWaterFixture.Get(Input, "_threadSafeWaterMap") == null) AttachNativeMap(1);
            object?[] capture = [Input, CreditService, null];
            Assert.True((bool)Native.Call(Contract, "TryCaptureCleanIntake", capture)!);
            object? result = null;
            Native.Transfer(() => result = Native.Mod("FireResponse.WardenEquipment").GetMethod("ConvertCreditedUnit", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, [inventory ?? Native.Source, capture[2], validate ?? (() => { }), commit ?? (() => { })]));
            return result!.ToString()!;
        }
        internal void RequireSaveExcluded() => Assert.Throws<TargetInvocationException>(() => Native.Call(Native.Resources, "ThrowIfSaveUnsafe"));
        public void Dispose() => Native.Dispose();
    }
}
