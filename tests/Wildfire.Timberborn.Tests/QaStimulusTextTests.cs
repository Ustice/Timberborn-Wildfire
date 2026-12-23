using Wildfire.Core;

namespace Wildfire.Timberborn.Tests;

public sealed class QaStimulusTextTests
{
    [Fact]
    public void AshWaterReplyAddsTaintPredictionToTheQueuedEventEvidence()
    {
        var result = new TimberbornQaAshWaterStimulusResult(
            "tainted", "tainted", 91, 3, 4, 2, WildfireMaterialClass.Tree, 77, 498,
            SetAsh: 3, SetAshContamination: 7, SetWater: 3, QueuedAshChangeCount: 1,
            QueuedWaterChangeCount: 1, ExpectedWaterTaintAttemptCount: 1, ExpectedWaterTaint: true);

        Assert.Equal("wildfire_timberborn_qa_ash_water_stimulus_queued target=tainted ash_quality=tainted " +
            "cell_index=91 x=3 y=4 z=2 target_material=Tree companion_target_id=77 initial_cell=498 " +
            "set_ash=3 set_ash_contamination=7 set_water=3 queued_ash_changes=1 queued_water_changes=1 " +
            "expected_water_taint_attempts=1", QaStimulusText.Event(result));
        Assert.Equal("queued_ash_water_stimulus_target=tainted_ash_quality=tainted_" +
            "target_index=91_target_x=3_target_y=4_target_z=2_target_material=Tree_companion_target_id=77_" +
            "initial_cell=498_set_ash=3_set_ash_contamination=7_set_water=3_queued_ash_changes=1_" +
            "queued_water_changes=1_expected_water_taint_attempts=1_expected_water_taint=true",
            QaStimulusText.Reply(result));
    }

    [Fact]
    public void DeltaKeepsAshAndPackedHeatInTheReplyAndEscapesTargetNamesInBothFormats()
    {
        var result = new TimberbornQaDeltaStimulusResult(
            "tainted-ash", 64, 4, 3, 2, WildfireMaterialClass.Crop, 7, 200, 15, 1,
            SetAsh: 3, SetAshContamination: 7, QueuedAshChangeCount: 1,
            BurnDamageTargetKey: "field \"B\"", SustainedHeatSetCell: 123);

        var queued = QaStimulusText.Event(result);
        Assert.Contains("set_heat=15 queued_heat_changes=1 set_smoke=placeholder ", queued);
        Assert.Contains(" burn_damage_target_key=field_'B' burn_damage_spec_id=placeholder ", queued);
        Assert.DoesNotContain("sustained_heat_set_cell", queued);

        var reply = QaStimulusText.Reply(result);
        Assert.Contains("set_heat=15_set_ash=3_set_ash_contamination=7_queued_heat_changes=1_queued_ash_changes=1_", reply);
        Assert.Contains("_burn_damage_target_key=field_'B'_burn_damage_spec_id=placeholder_", reply);
        Assert.Contains("_sustained_heat_set_cell=123_sustained_heat_requested_cycles=placeholder_", reply);
    }

    [Fact]
    public void StoredMaterialReplyAllowsAnEmptyQueueAndKeepsDistinctGoodsInTargetOrder()
    {
        var empty = new TimberbornQaStoredMaterialStimulusResult("all", 15, 0, []);
        var reply = QaStimulusText.Reply(empty);
        Assert.Contains("_target_count=0_target_key=placeholder_", reply);
        Assert.EndsWith("_target_keys=placeholder_target_good_ids=placeholder_set_heat=15_queued_heat_changes=0", reply);

        var full = empty with
        {
            QueuedHeatChangeCount = 3,
            Targets =
            [
                new("tank A", "Tank", "Badwater", 9, 91, 3, 4, 2, 1),
                new("pile", "Pile", "Explosives", 4, 92, 4, 4, 2, 1),
                new("tank B", "Tank", "Badwater", 6, 93, 5, 4, 2, 1)
            ]
        };
        Assert.Equal("wildfire_timberborn_qa_stored_material_stimulus_queued target=all target_count=3 " +
            "target_key=tank_A target_spec_id=Tank target_good_id=Badwater target_stock_before=9 " +
            "cell_index=91 x=3 y=4 z=2 set_heat=15 queued_heat_changes=3", QaStimulusText.Event(full));
        Assert.Contains("_target_keys=tank_A|pile|tank_B_target_good_ids=Badwater|Explosives_", QaStimulusText.Reply(full));
    }
}
