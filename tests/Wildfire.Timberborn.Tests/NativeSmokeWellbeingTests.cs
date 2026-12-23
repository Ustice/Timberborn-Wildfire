using System.IO.Compression;
using System.Text.Json;
using static Wildfire.Timberborn.Tests.NativeSmokeDeliveryFixture;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeSmokeWellbeingTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Theory]
    [InlineData(4, 1f)]
    [InlineData(5, 1.2f)]
    [InlineData(10, 1.4f)]
    public void AdultWorkingSpeedSurvivesATierChangeAndSmokeRecovery(int score, float expected)
    {
        var live = new NativeSmokeDeliveryFixture();
        live.Add(A, worker: true);
        var manager = LoadTiers(live, 5);
        Assert.Equal(1.2f, live.Speed(A), 5);
        for (uint tick = 3; tick < 24; tick++) live.Dispatch(tick, true, A);
        Call(manager, "UpdateBonuses", 5, score);

        var resumed = new NativeSmokeDeliveryFixture();
        resumed.Add(A, worker: true);
        LoadTiers(resumed, score);
        Assert.Equal(expected, resumed.Speed(A), 5);
        Call(resumed.CreateResidents(), "RestoreSmoke", live.RoundTripSmoke());
        Compare("coughing", expected, expected);

        float liveCough = live.Speed(A);
        float resumedCough = resumed.Speed(A);
        Dispatch(24, true);
        Compare("choking", liveCough, resumedCough);

        Dispatch(25, false);
        Assert.Equal(live.History(), resumed.History());
        Assert.Equal(expected, live.Speed(A), 5);
        Assert.Equal(expected, resumed.Speed(A), 5);

        void Dispatch(uint tick, bool exposed)
        {
            live.Dispatch(tick, exposed, A);
            resumed.Dispatch(tick, exposed, A);
        }

        void Compare(string phase, float previousLive, float previousResumed)
        {
            Assert.Equal(live.History(), resumed.History());
            Assert.True(live.Speed(A) < previousLive);
            Assert.True(resumed.Speed(A) < previousResumed);
            // Measure the restart gap without requiring it to persist.
            if (score == 5) Assert.Equal(live.Speed(A), resumed.Speed(A), 5);
            output.WriteLine($"{phase} live={live.Speed(A):F3} resumed={resumed.Speed(A):F3}");
        }
    }

    // Supply the score and a single installed adult blueprint. Timberborn
    // resolves the tiers and removes and applies its own contributions.
    private static object LoadTiers(NativeSmokeDeliveryFixture worker, int score)
    {
        var native = NativeManagedTestContext.ProxyContracts;
        using var zip = ZipFile.OpenRead(Path.Combine(native.ManagedPath, "../StreamingAssets/Modding/Blueprints.zip"));
        using var file = zip.GetEntry("WellbeingTiers/WellbeingTier.Adult.WorkingSpeed.blueprint.json")!.Open();
        using var document = JsonDocument.Parse(file);
        var type = T("Timberborn.Wellbeing", "WellbeingTierSpec");
        var tiers = Array.CreateInstance(type, 1);
        tiers.SetValue(document.RootElement.GetProperty("WellbeingTierSpec").Deserialize(type), 0);
        var specs = NativePersistenceProxy.Create(T("Timberborn.BlueprintSystem", "ISpecService"),
            (method, _) => method.Name == "GetSpecs" ? tiers : throw new NotSupportedException(method.Name));
        var service = Activator.CreateInstance(T("Timberborn.Wellbeing", "WellbeingTierService"), specs)!;
        Call(service, "Load");

        var tracker = Blank(T("Timberborn.Wellbeing", "WellbeingTracker"));
        native.AttachComponents([tracker], T("Timberborn.Bots", "BotSpec"), T("Timberborn.Beavers", "Child"));
        Set(tracker, "<Wellbeing>k__BackingField", score);
        var manager = Blank(T("Timberborn.Wellbeing", "WellbeingTierManager"));
        Set(manager, "_wellbeingTracker", tracker);
        Set(manager, "_wellbeingTierService", service);
        Set(manager, "_bonusManager", worker.Bonuses(A));
        Call(manager, "PostLoadEntity");
        return manager;
    }
}
