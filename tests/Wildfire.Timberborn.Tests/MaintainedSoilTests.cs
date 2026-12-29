using System.Reflection;
using System.Runtime.CompilerServices;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Timberborn.Tests;

public sealed class MaintainedSoilTests
{
    private static uint Soil(byte ash, byte taint = 0) =>
        new WildfireTransportFieldState(0, 0, 0, ash, taint, false).Pack();

    [Fact]
    public void SamePlotSurvivesDeliveryAndHarvestWithNoSecondDoseUntilDepleted()
    {
        var orders = new FertilizerOrders();
        orders.Add(0, maintain: true);
        var field = new TimberbornAshFieldService();
        bool Due() => orders.Contains(0) && field.CanAcceptFertileAsh(0, orders.Limit(0));
        Assert.True(Due());
        using var trip = orders.TryClaim(0)!;
        Assert.Equal(1, trip.Limit);
        trip.Complete();
        field.RecordApplication(0);
        Assert.False(Due());
        Assert.Empty(field.WorkedSoil);
        Assert.Throws<InvalidOperationException>(trip.Complete);
        field.SyncFromTransportFields(1, [Soil(1)], 8);
        Assert.False(Due());

        Assert.Equal(new[] { 0 }, field.WorkedSoil);
        // Round-trip both the packed quantity and sparse soil history.
        var snapshot = TimberbornWildfirePersistenceSnapshot.Empty with
        {
            FireSim = new(1, 1, 1, 1, [0], [Soil(1)]),
            AshField = field.SaveSnapshot(),
        };
        var saved = TimberbornWildfirePersistenceCodec.Encode(snapshot);
        field = new();
        TimberbornWildfirePersistenceCodec.RestoreAshState(field, TimberbornWildfirePersistenceCodec.Decode(saved), 10);
        Assert.False(Due());
        Assert.Equal(new[] { 0 }, field.WorkedSoil);
        Assert.Equal(1.03333f, Assert.Single(field.Entries).Value.GrowthMultiplier(), 4);
        Assert.Equal(0, field.CalculateCollectedFertileStrengthRemoval(0, 1).StrengthRemoved);
        Assert.Equal(0, field.ApplyDayDecay(2, 22).DecayedAshCellCount);
        Assert.Equal(1, field.ApplyDayDecay(3, 23).DecayedAshCellCount);
        field.SyncFromTransportFields(4, [0], 23);
        Assert.True(Due());
        Assert.Empty(field.WorkedSoil);
        using var next = orders.TryClaim(0)!;
        Assert.True(next.IsCurrent);
        orders.Remove(0);
        Assert.False(next.IsCurrent);
        Assert.False(Due());
    }

    [Fact]
    public void ErasingTheMarkLeavesWorkedSoilAloneAndExcessFalloutCollectible()
    {
        var orders = new FertilizerOrders();
        orders.Add(0, maintain: true);
        var field = new TimberbornAshFieldService();
        field.RecordApplication(0);
        field.SyncFromTransportFields(1, [Soil(1)], 8);
        var tiles = field.WorkedSoil;
        orders.Remove(0);
        field.SyncFromTransportFields(2, [Soil(3)], 9);
        Assert.Same(tiles, field.WorkedSoil);
        var surplus = field.CalculateCollectedFertileStrengthRemoval(0, 3);
        Assert.Equal(2, surplus.StrengthRemoved);
        Assert.False(surplus.RemovedEntry);
        var survey = new AshSurvey(null);
        survey.Include(new(0, 0, 3, 0), false, field.Entries[0]);
        Assert.Equal(1, survey.Protected);
        Assert.Equal(2, survey.Fertile);
        Assert.Equal(2, survey.NearestFertile!.Value.Strength);
        field.SyncFromTransportFields(3, [Soil(1)], 9);
        Assert.Equal(0, field.Entries[0].LooseStrength);
        field.SyncFromTransportFields(4, [0], 10);
        field.SyncFromTransportFields(5, [Soil(1)], 11);
        Assert.Equal(1, field.Entries[0].LooseStrength);
    }

    [Theory]
    [InlineData(1, "Wildfire.Ash.LastDecay")]
    [InlineData(2, "Wildfire.Ash.NextDecay")]
    public void FirstDecayAfterFalloutConsumesFertilizerAndLeavesTheLooseCountIntact(byte loose, string pileDecay)
    {
        var field = new TimberbornAshFieldService();
        field.RecordApplication(0);
        field.SyncFromTransportFields(1, [Soil(1)], 8);
        uint mixed = Soil((byte)(loose + 1));
        field.SyncFromTransportFields(2, [mixed], 9);
        var restored = new TimberbornAshFieldService();
        restored.RestoreSnapshot(2, field.SaveSnapshot(), 9);

        AshDepositReading Inspect(uint packed)
        {
            var area = new AshGatheringArea(new FireGrid(1, 1, 1), 0, 0, 0, [packed]);
            var entry = restored.Entries[0];
            return new(area.AtCenter(entry)!.Value, entry);
        }

        var before = Inspect(mixed);
        Assert.Equal(loose, before.Units);
        Assert.Equal(8, before.TenthsRemaining(22, .25f));
        Assert.Equal("Wildfire.Ash.FertilizerDecay", before.DecayKey);
        Assert.Equal(1, restored.ApplyDayDecay(3, 23).DecayedAshCellCount);
        restored.SyncFromTransportFields(4, [Soil(loose)], 23);
        var after = Inspect(Soil(loose));
        Assert.Equal(loose, after.Units);
        Assert.Equal(150, after.TenthsRemaining(23, 0));
        Assert.Equal(pileDecay, after.DecayKey);
    }

    [Fact]
    public void TaintedAshIsRemovableAndDoesNotRequestCleanAshUntilCleared()
    {
        var field = new TimberbornAshFieldService();
        field.RecordApplication(0);
        field.SyncFromTransportFields(1, [Soil(1)], 4);
        field.SyncFromTransportFields(2, [Soil(2, 3)], 5);
        Assert.Empty(field.WorkedSoil);
        Assert.Equal(2, field.Entries[0].LooseStrength);
        Assert.Empty(field.CaptureGrowthRequests());
        Assert.False(field.CanAcceptFertileAsh(0, 1));
        field.SyncFromTransportFields(3, [0], 6);
        Assert.True(field.CanAcceptFertileAsh(0, 1));
    }

    [Fact]
    public void WashedDoseIsReplacedEvenWhenTotalWorkedAreaStaysConstant()
    {
        var field = new TimberbornAshFieldService();
        field.RecordApplication(1);
        field.SyncFromTransportFields(1, [Soil(2), Soil(1)], 1);
        var previous = field.WorkedSoil;
        field.RecordApplication(0);
        field.SyncFromTransportFields(2, [Soil(3), 0], 1);
        Assert.Equal(new[] { 1 }, previous);
        Assert.Equal(new[] { 0 }, field.WorkedSoil);
        field.Clear();
        Assert.Empty(field.WorkedSoil);
    }

    [Fact]
    public void InstalledPlantingFinderSupportsBothSelectionAndArrivalCheck()
    {
        using var context = new NativeManagedTestContext();
        var finder = context.LoadNative("Timberborn.Planting").GetType("Timberborn.Planting.PlantingSpotFinder", true)!;
        var bind = context.LoadMod().GetType("Wildfire.Timberborn.Compatibility.NativePlanting", true)!
            .GetMethod("Bind", BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.NotNull(bind.Invoke(null, [RuntimeHelpers.GetUninitializedObject(finder)]));
        Assert.Null(bind.Invoke(null, [new object()]));
    }

    [Fact]
    public void OldOrdersStayFiniteAndNewMarksPersistAcrossNativeSaveLoad()
    {
        var native = NativeManagedTestContext.ProxyContracts;
        var mod = native.LoadMod();
        var keys = mod.GetType("Wildfire.Timberborn.Tools.TimberbornFertilizeDesignationPersistenceKeys")!;
        object Key(string name) => keys.GetField(name)!.GetValue(null)!;
        var state = new Dictionary<object, string> { [Key("ForestryDesignations")] = "17,17, -1,invalid" };
        object Proxy(string assembly, string name, Func<MethodInfo, object?[], object?> call) =>
            NativePersistenceProxy.Create(native.LoadNative(assembly).GetType(assembly + "." + name)!, call);
        object Store(string name) => Proxy("Timberborn.Persistence", name, (m, a) =>
        {
            if (m.Name == "Set") { state[a[0]!] = (string)a[1]!; return null; }
            if (m.Name == "Has") return state.ContainsKey(a[0]!);
            if (m.Name == "Get") return state[a[0]!];
            throw new NotSupportedException(m.Name);
        });
        var loader = Proxy("Timberborn.WorldPersistence", "ISingletonLoader", (_, args) =>
        { args[1] = Store("IObjectLoader"); return true; });
        var saver = Proxy("Timberborn.WorldPersistence", "ISingletonSaver", (_, _) => Store("IObjectSaver"));
        var service = mod.GetType("Wildfire.Timberborn.Tools.TimberbornFertilizeDesignationService")!;
        for (int i = 0; i < 2; ++i)
        {
            var instance = Activator.CreateInstance(service, loader)!;
            service.GetMethod("Load")!.Invoke(instance, null);
            if (i == 0) service.GetMethod("AddFertilizeDesignation")!.Invoke(instance, [29]);
            service.GetMethod("Save")!.Invoke(instance, [saver]);
            Assert.Equal("17", state[Key("CropDesignations")]);
            Assert.Equal("29", state[Key("Maintained")]);
            Assert.Empty(state[Key("ForestryDesignations")]);
        }
    }
}
