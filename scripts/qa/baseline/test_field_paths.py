import unittest

from frame_clock import FireClock, Interval
from material_report import rebuild_counts

KERNEL = "wildfire_timberborn_gpu_dispatch_kernel_completed"
SIMULATE = KERNEL + " kernel=SimulateChangedFields"
APPLY = KERNEL + " kernel=ApplyChangedFields"


def sample(tick, events, settle, capture, change="none"):
    added, removed = change.count("+"), change.count("-")
    reused = change == "none"
    lines = [
        f"wildfire_owned_runtime_profile tick={tick} layout_reused={reused} "
        f"layout_change={'None' if reused else 'Membership'} capture_ms=1 reread_ms=0 membership_ms=1 plan_ms=1 "
        f"member_seed={tick == 91} member_count={8 + added - removed} member_created={added} member_deleted={removed} "
        f"member_added={added} member_removed={removed} missed_added=0 missed_removed=0 member_changes={change} "
        f"native_rechecked_bodies=0 native_projection_reused={reused}",
        f"wildfire_timberborn_delta_consumer_completed tick={tick} started_burning=0",
        f"wildfire_stage_cost tick={tick} capture_us={capture} settle_us={settle} settle_heap=0 capture_heap=0"
        + ("" if reused else " project_us=3500 project_heap=0"),
    ]
    return "\n".join([f"{name} tick={tick}" for name in events] + lines)


class FieldPathTests(unittest.TestCase):
    def setUp(self):
        self.rows = [Interval(ms, a, b, 0, fire=FireClock(90))
                     for ms, a, b in [(50, 0, 2), (120, 2, 4), (40, 4, 5), (83, 5, 7)]]

    def test_pair_stages_before_median_and_count_rebuild_work(self):
        log = "\n".join([sample(91, [SIMULATE], 1000, 9000), sample(92, [SIMULATE], 8000, 2000),
                         sample(93, [SIMULATE], 2000, 3000), sample(94, [SIMULATE], 4500, 5000, "-Crop")])
        result = rebuild_counts(self.rows, log)
        self.assertEqual(result["stageTotalMedianMs"], dict(reuse=10, rebuild=13))
        self.assertEqual(result["fieldPaths"], [
            dict(layout="Membership", members="-Crop", path="simulation", n=1, frameMs=83, stagesMs=13, settleMs=4.5),
            dict(layout="None", members="none", path="simulation", n=3, frameMs=50, stagesMs=10, settleMs=2)])

    def test_readback_can_follow_a_cold_edit_and_direct_upload_can_skip_it(self):
        log = "\n".join([sample(91, ["wildfire_field_rest"], 10, 100),
                         sample(92, [APPLY, "wildfire_field_updates", "wildfire_field_wetness"], 20, 100),
                         sample(93, [APPLY, SIMULATE, "wildfire_field_updates"], 30, 100),
                         sample(94, ["wildfire_initial_upload", "wildfire_field_material"], 40, 100, "+Crop"),
                         sample(95, [SIMULATE], 999, 999)])
        result = rebuild_counts(self.rows, log)
        self.assertEqual({p["path"]: p["settleMs"] for p in result["fieldPaths"]},
                         dict(rest=.01, wetness=.02, simulation=.03, material=.04))
        for bad in [log.replace(SIMULATE, APPLY), log + "\nwildfire_field_rest tick=94",
                    log.replace("wildfire_field_rest tick=91", SIMULATE + " tick=92")]:
            with self.assertRaisesRegex(ValueError, "field path"):
                rebuild_counts(self.rows, bad)

    def test_material_frames_split_only_on_observed_transfer_evidence(self):
        direct = "wildfire_initial_upload"
        read = "wildfire_timberborn_gpu_readback_completed"
        material = "wildfire_field_material"
        log = "\n".join([sample(91, [direct, material], 10, 100),
                         sample(92, [APPLY, read, material], 20, 100),
                         sample(93, [material], 30, 100),
                         sample(94, [read, SIMULATE], 40, 100)])
        paths = rebuild_counts(self.rows, log)["fieldPaths"]
        self.assertEqual({p["transfer"]: (p["n"], p["frameMs"]) for p in paths if p["path"] == "material"},
                         {"initialUpload": (1, 50), "deltaReadback": (1, 120), "unknown": (1, 40)})
        self.assertNotIn("transfer", next(p for p in paths if p["path"] == "simulation"))

        # Even a frame excluded from timing must have consistent evidence.
        rows = [Interval(170, 0, 4, 0, fire=FireClock(90)), *self.rows[2:]]
        for bad in [log + f"\n{read} tick=91", log + f"\n{direct} tick=91",
                    log.replace(material + " tick=91", "wildfire_field_rest tick=91"),
                    log.replace(material + " tick=92", "wildfire_field_rest tick=92")]:
            with self.assertRaisesRegex(ValueError, "transfer"):
                rebuild_counts(rows, bad)

    def test_replacement_has_one_frame_and_requires_rebuild_timing(self):
        log = "\n".join([sample(t, ["wildfire_field_rest"], 10, 100) for t in range(91, 94)] +
                        [sample(94, [KERNEL + " kernel=SimulateFullGrid"], 30, 100, "+Tree,-Tree")])
        paths = rebuild_counts(self.rows, log)["fieldPaths"]
        self.assertEqual((paths[0]["members"], paths[0]["n"]), ("multiple", 1))
        with self.assertRaisesRegex(ValueError, "settle"):
            rebuild_counts(self.rows, log.replace("settle_us=30", "other_us=30").replace(
                "settle_heap=0 capture_heap=0 project", "other_heap=0 capture_heap=0 project"))

    def test_multi_step_frames_are_excluded_but_all_steps_need_evidence(self):
        rows = [Interval(170, 0, 4, 0, fire=FireClock(90)), *self.rows[2:]]
        log = "\n".join(sample(t, ["wildfire_field_rest"], 30, 100) for t in range(91, 95))
        self.assertEqual(rebuild_counts(rows, log)["fieldPaths"][0]["n"], 2)
        with self.assertRaisesRegex(ValueError, "field path"):
            rebuild_counts(rows, log.replace("wildfire_field_rest tick=91", ""))
        legacy = log.replace("wildfire_field_rest", "wildfire_legacy")
        self.assertNotIn("fieldPaths", rebuild_counts(rows, legacy))
