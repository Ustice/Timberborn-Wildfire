using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;

namespace Wildfire.Timberborn.Tests;

public sealed partial class OwnedWorldAdvancementTests
{
    private static TimberbornInitialMaterialBody Home(string template) => new(A, template,
        TimberbornInitialBodyShape.Structure, [new(new(0, 0, 0), 3), new(new(1, 0, 0), 4)], [], [],
        [new("Log", 12)]);

    private static void FolktailsHomeRepairSurvivesReload() => VerifyHomeRepair("Lodge.Folktails");
    private static void IronTeethHomeRepairSurvivesReload() => VerifyHomeRepair("Barrack.IronTeeth");

    private static void VerifyHomeRepair(string template)
    {
        string instance = template + "(Clone)";
        using var f = new RuntimeFixture([Home(instance), ClosureBuilding(B, 5)]);
        var start = f.Save().OwnedMaterial!.CaptureSimulation();
        var sim = f.Session.Simulator;
        sim.RegisterChange(new(3, SetFuel: 0));
        sim.RegisterChange(new(4, SetFuel: 1));
        sim.RegisterChange(new(5, SetFuel: 0));
        f.Step();
        var afterFire = f.Save();
        Assert.Equal(2, afterFire.Consequences.BurnDamageStates.Count);
        int payments = 0;
        var order = new CompletedHomeRepair(A, template, [new("Log", 12)], () =>
        {
            Assert.Throws<InvalidOperationException>(() => f.Save());
            payments++;
        });
        sim.MaterialHandoffCapacity = 1;
        f.Water.Pending = true;
        Assert.Null(f.Step(order));
        Assert.Equal(0, payments);
        Assert.Equal(0, f.Water.Commits);
        sim.MaterialHandoffCapacity = 2;
        Assert.NotNull(f.Step(order));
        Assert.Equal(1, payments);
        Assert.Equal(1, f.Water.Commits);
        var repaired = f.Save();
        var field = repaired.OwnedMaterial!.CaptureSimulation();
        Assert.Equal(start.TargetIds, field.TargetIds);
        Assert.Equal(start.SlotIds, field.SlotIds);
        Assert.Equal(start.MaterialAuthority.KnownSlots, field.MaterialAuthority.KnownSlots);
        Assert.Empty(field.MaterialAuthority.Archives);
        Assert.Equal(start.Cells[3..5], field.Cells[3..5]);
        Assert.Equal(0, PackedCell.Fuel(field.Cells[5]));
        Assert.Equal(0, Assert.Single(f.Session.Damage.States.Values, s => s.SpecId == instance).DamageTaken);
        Assert.True(Assert.Single(f.Session.Damage.States.Values, s => s.SpecId != instance).DamageTaken > 0);
        var empty = TimberbornWildfirePersistenceSnapshot.Empty;
        using var restored = TimberbornOwnedWorldSession<RetiredDetachmentSimulatorFixture>.PrepareCompleteRestore(
            repaired, snapshot => new(snapshot), (_, _) => f.Current, f.Effects, f.Resources);
        Assert.Equal(TimberbornWildfirePersistenceCodec.Encode(repaired),
            TimberbornWildfirePersistenceCodec.Encode(restored.Capture(empty.AshField, empty.BeaverBehavior)));
        sim.RegisterChange(new(3, SetFuel: 0));
        f.Step();
        f.Step(order);
        Assert.Equal(1, payments);
        Assert.Equal(0, PackedCell.Fuel(f.Save().OwnedMaterial!.CaptureSimulation().Cells[3]));
        Assert.True(Assert.Single(f.Session.Damage.States.Values, s => s.SpecId == instance).DamageTaken > 0);
    }

    private static void InterruptedPaymentBlocksSaveAndRetry()
    {
        const string template = "Lodge.Folktails";
        using var f = new RuntimeFixture([Home(template)]);
        f.Session.Simulator.RegisterChange(new(3, SetFuel: 0));
        f.Step();
        int attempts = 0;
        var order = new CompletedHomeRepair(A, template, [new("Log", 12)], () =>
        {
            attempts++;
            throw new InvalidOperationException("Interrupted delivery.");
        });
        var failure = Assert.Throws<FireSimStepInputException>(() => f.Step(order));
        Assert.Equal(FireSimStepInputOutcome.Indeterminate, failure.Outcome);
        Assert.True(f.Resources.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(() => f.Save());
        Assert.Throws<InvalidOperationException>(() => f.Step(order));
        Assert.Equal(1, attempts);
    }

    private static void ActiveHeatWrongOwnerWrongPriceAndUncertainReceiptCannotSpendTheOrder()
    {
        const string template = "Lodge.Folktails";
        using var f = new RuntimeFixture([Home(template)]);
        var sim = f.Session.Simulator;
        int payments = 0;
        CompletedHomeRepair Order(Guid home, int logs) => new(home, template, [new("Log", logs)], () => payments++);
        var ready = Order(A, 12);
        sim.RegisterChange(new(3, SetFuel: 0));
        sim.RegisterChange(new(4, SetHeat: 5));
        f.Step();
        f.Step(ready);
        sim.RegisterChange(new(4, SetHeat: 0));
        f.Step(ready);
        f.Step(Order(B, 12));
        f.Step(new CompletedHomeRepair(A, "MiniLodge.Folktails", [new("Log", 12)], () => payments++));
        f.Step(Order(A, 11));
        f.Step(Order(A, 13));
        Assert.Equal(0, payments);
        Assert.Equal(0, PackedCell.Fuel(f.Save().OwnedMaterial!.CaptureSimulation().Cells[3]));
        sim.FailAt = "Receipt";
        Assert.Throws<FireSimStepInputException>(() => f.Step(ready));
        Assert.Equal(0, payments);
        Assert.True(f.Resources.IsIndeterminate);
        Assert.Throws<InvalidOperationException>(() => f.Save());
    }
}
