import unittest

from frame_clock import Interval
from material_report import layout_costs, preparation, rebuild_counts


class MaterialReportTests(unittest.TestCase):
    def test_exposure_coverage_counts_resident_steps_and_rejects_gaps(self):
        rows = [Interval(120, 1, 2, 0), Interval(170, 2, 4, 1)]
        log = "\n".join(
            f"wildfire_owned_runtime_profile tick={tick} layout_reused=False "
            f"capture_ms=8 reread_ms=1 membership_ms=1 plan_ms=3\n"
            f"wildfire_timberborn_delta_consumer_completed tick={tick} started_burning=0\n"
            f"wildfire_timberborn_beaver_field_exposure_sampled tick={tick} available=true "
            f"sampled_beavers={100-skips} exposed_beavers=2 skipped_no_position_api=0 "
            f"skipped_bounded_sampling={skips}"
            for tick, skips in [(1, 59), (2, 0), (3, 12)])
        self.assertEqual(rebuild_counts(rows, log)["exposure"],
                         dict(steps=2, sampled=141, exposed=4, positionSkips=0,
                              boundedSkips=59, partialSteps=1, worstSkip=59))
        with self.assertRaises(ValueError):
            rebuild_counts(rows, log.replace("sampled tick=2", "sampled tick=3"))

        paired = log.replace("available=true", "available=true settled=True") + "".join(
            f"\nwildfire_timberborn_followup_profile tick={t} beavers_ms={ms}"
            for t, ms in [(1, 1), (2, 51), (3, 70)])
        result = rebuild_counts(rows, paired)
        self.assertEqual(result["exposure"]["settledSteps"], 2)
        self.assertEqual(result["residentFollowupMs"], dict(steps=2, median=26, p95=51, peak=51, over50=1))
        for bad in (paired.replace("settled=True", "", 1), paired.replace("profile tick=2 beavers", "profile tick=3 beavers"),
                    paired.replace("beavers_ms=1", "beavers_ms=nan")):
            with self.assertRaises(ValueError):
                rebuild_counts(rows, bad)

    def test_rebuild_counts_use_tick_alignment_and_do_not_count_quit_events(self):
        rows = [Interval(16, 0, 1, 0), Interval(120, 1, 2, 0), Interval(170, 2, 4, 1)]
        log = "\n".join(
            f"wildfire_owned_runtime_profile tick={tick} layout_reused={tick == 2} "
            f"capture_ms={tick} reread_ms=0.5 membership_ms=1 plan_ms=3\n"
            f"wildfire_timberborn_delta_consumer_completed tick={tick} started_burning={tick - 1}"
            for tick in range(1, 4))
        summary = rebuild_counts(rows, log)
        self.assertEqual(summary["all"], dict(n=2, rebuilt=1, slowRebuilt=1, slowReusedGc=1))
        self.assertEqual(summary["ignitions"], 1)
        costs = summary["costs"]["all"]
        self.assertEqual(costs["rebuild"]["medianMs"], dict(capture=1.5, plan=4))
        self.assertEqual(costs["reuse"]["intervals"]["gc"], 1)
        self.assertEqual(costs["reuse"]["intervals"]["median"], 170)
        self.assertEqual(summary["costs"]["morning"], {})
        with self.assertRaises(ValueError):
            rebuild_counts(rows, log.replace("plan_ms=3", "plan_ms=nan"))
        with self.assertRaises(ValueError):
            rebuild_counts(rows, log.replace("tick=1", "tick=2"))

    def test_frame_scan_uses_the_last_cumulative_reading_in_the_trial(self):
        rows = [Interval(65, 0, 2, 0), Interval(80, 2, 4, 0)]
        log = "\n".join(
            f"wildfire_owned_runtime_profile tick={t} layout_reused=True "
            f"capture_ms=1 reread_ms=0 membership_ms=1 plan_ms=3 frame_scan_cells={cells} frame_scan_ms={ms}\n"
            f"wildfire_timberborn_delta_consumer_completed tick={t} started_burning=0"
            for t, cells, ms in [(1, 65536, 1), (2, 65536, 1.125), (3, 80000, 2)])
        self.assertEqual(rebuild_counts(rows, log)["frameScan"], dict(cells=65536, elapsedMs=1.125))
        for replacement in ("0 frame_scan_ms=2", "65536 frame_scan_ms=nan", "65536 frame_scan_ms=.5", "65536"):
            bad = log.replace("65536 frame_scan_ms=1.125", replacement)
            with self.assertRaises(ValueError):
                rebuild_counts(rows, bad)

    def test_index_wait_cannot_also_be_counted_as_part_of_handoff(self):
        rows = [Interval(70, 0, 2, 0)]
        log = ("wildfire_owned_runtime_profile tick=1 layout_reused=False "
               "capture_ms=8 reread_ms=1 membership_ms=1 plan_ms=12\n"
               "wildfire_timberborn_delta_consumer_completed tick=1 started_burning=0\n"
               "wildfire_stage_cost tick=1 index_us=400 index_heap=0 reconcile_us=6000 reconcile_heap=0 "
               "index_wait_us=2200 index_wait_heap=1024 index_check_us=1400 index_check_heap=0")
        report = rebuild_counts(rows, log)
        self.assertEqual(report["stageTotalMedianMs"], {"rebuild": 10})
        self.assertEqual(report["stageMedianMs"]["rebuild"]["index_wait"], 2.2)
        for bad in (log + " handoff_us=9600 handoff_heap=1024", log.replace("index_check", "other"),
                    log.replace("layout_reused=False", "layout_reused=True")):
            with self.assertRaisesRegex(ValueError, "index"):
                rebuild_counts(rows, bad)

    def test_stage_medians_cover_exactly_the_accepted_steps(self):
        rows = [Interval(65, 0, 2, 0), Interval(119, 2, 4, 1)]
        log = "\n".join(
            f"wildfire_owned_runtime_profile tick={t} layout_reused=False "
            f"capture_ms=8 reread_ms=1 membership_ms=1 plan_ms=3\n"
            f"wildfire_timberborn_delta_consumer_completed tick={t} started_burning=0\n"
            f"wildfire_stage_cost tick={t} project_us={t * 1000} registry_us=123 registry_heap=-1024 project_heap={2048 * t}"
            for t in (1, 2, 3))
        self.assertEqual(rebuild_counts(rows, log)["stageMedianMs"],
                         {"rebuild": {"project": 1.5, "registry": 0.123}})
        heap = rebuild_counts(rows, log)["medianNetHeapKiB"]["rebuild"]
        self.assertEqual(heap, {"n": 1, "total": 1, "stages": {"project": 2, "registry": -1}})
        with self.assertRaisesRegex(ValueError, "heap"):
            rebuild_counts(rows, log.replace("registry_heap=-1024", "", 1))
        for bad in ("", "registry_us=-1"):
            with self.assertRaisesRegex(ValueError, "stage"):
                rebuild_counts(rows, log.replace("registry_us=123", bad, 1))

    def test_inner_read_timers_are_subsets_and_must_cover_both_kinds_of_step(self):
        rows = [Interval(65, 0, 2, 0), Interval(119, 2, 4, 0)]
        log = "\n".join(
            f"wildfire_owned_runtime_profile tick={tick} layout_reused={tick == 2} "
            f"capture_ms=20 reread_ms=3 membership_ms=1 plan_ms=4 "
            f"native_bodies_ms={13 + tick} native_environment_ms=5\n"
            f"wildfire_timberborn_delta_consumer_completed tick={tick} started_burning=0"
            for tick in (1, 2))
        costs = rebuild_counts(rows, log)["costs"]["all"]
        self.assertEqual(costs["reuse"]["medianMs"], dict(capture=23, plan=5, bodies=15, environment=5))
        self.assertEqual(costs["rebuild"]["medianMs"]["bodies"], 14)
        parallel = log.replace("native_environment_ms=5", "native_environment_ms=5 native_field_worker_ms=8")
        measured = rebuild_counts(rows, parallel)["costs"]["all"]["reuse"]["medianMs"]
        self.assertEqual(measured, dict(capture=23, plan=5, bodies=15, environment=5, fieldWorker=8, fieldOverlapMin=3))
        for bad in ["", "native_field_worker_ms=-1", "native_field_worker_ms=21"]:
            with self.assertRaises(ValueError):
                rebuild_counts(rows, parallel.replace("native_field_worker_ms=8", bad, 1))
        for bad in ["", "native_bodies_ms=16", "native_bodies_ms=nan", "native_bodies_ms=-1"]:
            with self.assertRaises(ValueError):
                rebuild_counts(rows, log.replace("native_bodies_ms=14", bad))

    def test_body_walk_ends_before_assembly_and_verification_belongs_to_reread(self):
        def sample(bodies, walk, **changes):
            plan = dict(layout_reused="False", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                        native_environment_ms=2, native_field_worker_ms=3, native_bodies_ms=bodies,
                        native_body_walk_ms=walk, native_environment_verify_ms=.5, native_bodies_verify_ms=3)
            return Interval(40, 0, 2, 0), dict(plan, **changes)

        # Assembly takes 1, 2 and 9 ms. Subtracting medians would give 7 ms.
        group = [sample(10, 9), sample(4, 2), sample(12, 3)]
        costs = layout_costs(group)["rebuild"]["medianMs"]
        self.assertEqual(costs, dict(capture=25, plan=1, bodies=10, environment=2, fieldWorker=3,
                                     fieldOverlapMin=1, bodyWalk=3, bodyAssembly=2,
                                     bodyVerify=3, environmentVerify=.5))
        for invalid in (sample(10, 11), sample(10, -1), sample(10, 2, native_field_worker_ms=5),
                        sample(10, 3, native_bodies_verify_ms=4.6), sample(10, float("nan"))):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                layout_costs([group[0], invalid])
        for key in ("native_body_walk_ms", "native_bodies_verify_ms", "native_environment_verify_ms", "native_bodies_ms"):
            row, plan = sample(10, 3)
            del plan[key]
            with self.subTest(missing=key), self.assertRaises(ValueError):
                layout_costs([group[0], (row, plan)])

    def test_binding_worker_overlaps_live_checks_and_both_fit_inside_the_walk(self):
        row = Interval(40, 0, 2, 0)
        plan = dict(layout_reused="True", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                    native_environment_ms=2, native_bodies_ms=15, native_body_walk_ms=9,
                    native_environment_verify_ms=.5, native_bodies_verify_ms=3, plant_worker_ms=7)
        old = layout_costs([(row, plan)])["reuse"]["medianMs"]
        self.assertEqual(old["bindingWorker"], 7)
        self.assertNotIn("bindings", old)
        split = dict(plan, native_bindings_ms=8, native_live_ms=6, native_join_tail_ms=1)
        costs = layout_costs([(row, split)])["reuse"]["medianMs"]
        self.assertEqual(costs, dict(old, bindings=8, bindingLive=6, bindingTail=1, walkOutsideBindings=1))
        for key in ("native_bindings_ms", "native_live_ms", "native_join_tail_ms", "plant_worker_ms",
                    "native_body_walk_ms"):
            bad = split.copy()
            del bad[key]
            with self.subTest(missing=key), self.assertRaises(ValueError):
                layout_costs([(row, bad)])
        for change in (dict(native_bindings_ms=10), dict(native_live_ms=7.01), dict(native_join_tail_ms=-1),
                       dict(plant_worker_ms=8.1), dict(plant_worker_ms=float("nan"))):
            with self.subTest(change=change), self.assertRaises(ValueError):
                layout_costs([(row, dict(split, **change))])
        with self.assertRaisesRegex(ValueError, "Incomplete native timing"):
            layout_costs([(row, split), (row, plan)])
        with self.assertRaises(ValueError):
            layout_costs([(row, dict(plan, plant_worker_ms=10))])

    def test_join_tail_counts_overlapping_ranges_only_once(self):
        row = Interval(40, 0, 2, 0)
        plan = dict(layout_reused="True", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                    native_environment_ms=2, native_bodies_ms=15, native_body_walk_ms=12,
                    native_environment_verify_ms=.5, native_bodies_verify_ms=3,
                    native_bindings_ms=11, native_live_ms=4, native_join_tail_ms=6)

        def costs(worker, left, right):
            reading = dict(plan, plant_worker_ms=worker, native_left=left, native_right=right)
            result = layout_costs([(row, reading)])["reuse"]["medianMs"]
            return tuple(result[k] for k in ("bindingTailRead", "bindingTailInline", "bindingTailGap", "bindingTailReturn"))

        # Live checks end at 5. The caller runs one range while the other finishes.
        self.assertEqual(costs(6, "2,8,worker", "7,10,caller"), (5, 3, 0, 1))
        self.assertEqual(costs(6, "7,10,caller", "2,8,worker"), (5, 3, 0, 1))
        self.assertEqual(costs(3, "3,6,worker", "8,10,worker"), (3, 0, 2, 1))
        self.assertEqual(costs(4, "1,5,worker", "2,3,worker"), (0, 0, 0, 6))
        self.assertEqual(costs(3, "6,9,worker", "7,8,worker"), (3, 0, 1, 2))
        self.assertEqual(costs(3, "8,11,caller", "5,8,caller"), (6, 6, 0, 0))
        # Monotonic stamps rounded independently to milliseconds with three decimals.
        self.assertEqual(costs(4.001, "1,5,worker", "5,9,caller"), (4, 4, 0, 2))

        for bad in ("nan,5,worker", "3,1,worker", "2,12,worker", "2,5,main", "1,8,worker",
                    "3,7,caller", "6,8,caller", "1,2", "1,2,worker,extra"):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                costs(4, bad, "5,9,caller")
        with self.assertRaises(ValueError):
            layout_costs([(row, dict(plan, plant_worker_ms=3, native_left="0,3,worker"))])

    def test_range_clocks_require_the_enclosing_join_including_serial_rows(self):
        row = Interval(40, 0, 2, 0)
        plan = dict(layout_reused="False", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                    native_environment_ms=2, native_bodies_ms=15, native_body_walk_ms=12,
                    native_environment_verify_ms=.5, native_bodies_verify_ms=3, plant_worker_ms=0,
                    native_left="-", native_right="-")
        with self.assertRaises(ValueError):
            layout_costs([(row, plan)])
        serial = dict(plan, native_bindings_ms=0, native_live_ms=0, native_join_tail_ms=0)
        result = layout_costs([(row, serial)])["rebuild"]["medianMs"]
        self.assertEqual(result["bindingTailRead"], 0)
        self.assertEqual(result["walkOutsideBindings"], 12)
        with self.assertRaisesRegex(ValueError, "Missing ranges"):
            layout_costs([(row, dict(serial, plant_parallel=28))])
        with self.assertRaisesRegex(ValueError, "Incomplete native timing"):
            layout_costs([(row, serial), (row, {k: v for k, v in serial.items()
                                                if k not in ("native_left", "native_right")})])

    def test_field_overlap_uses_matched_steps_before_taking_medians(self):
        def sample(worker, environment):
            return Interval(40, 0, 2, 0), dict(layout_reused="True", capture_ms=20, reread_ms=1,
                                              plan_ms=1, membership_ms=0, native_bodies_ms=10,
                                              native_environment_ms=environment, native_field_worker_ms=worker)

        # Per-step lower bounds are 0, 7 and 1 ms. Subtracting the medians
        # instead would incorrectly report 3 ms of overlap.
        group = [sample(0, 5), sample(8, 1), sample(10, 9)]
        self.assertEqual(layout_costs(group)["reuse"]["medianMs"]["fieldOverlapMin"], 1)
        self.assertEqual(layout_costs([sample(1, 2)])["reuse"]["medianMs"]["fieldOverlapMin"], 0)
        with self.assertRaisesRegex(ValueError, "outside native read"):
            layout_costs([sample(14, 2)])

    def test_costs_omit_double_steps_and_pair_stages_before_taking_the_median(self):
        rows = [Interval(65, 0, 2, 0), Interval(119, 2, 4, 0), Interval(72, 4, 5, 0),
                Interval(215, 5, 9, 1)]
        log = "\n".join(
            f"wildfire_owned_runtime_profile tick={tick} layout_reused=False "
            f"capture_ms={capture} reread_ms={verify} membership_ms=1 plan_ms=3\n"
            f"wildfire_timberborn_delta_consumer_completed tick={tick} started_burning=0"
            for tick, (capture, verify) in enumerate([(2, 10), (12, 1), (5, 2), (99, 0), (99, 0)], 1))
        costs = rebuild_counts(rows, log)["costs"]["all"]
        self.assertEqual(list(costs), ["rebuild"])
        self.assertEqual(costs["rebuild"]["medianMs"]["capture"], 12)
        self.assertEqual(costs["rebuild"]["intervals"]["n"], 3)
        with self.assertRaises(ValueError):
            rebuild_counts(rows, log.replace("reread_ms=1 ", "reread_ms=-1 "))

    def test_preparation_counts_each_published_copy_once_and_includes_work_before_use(self):

        row = dict(fuel_ready="512", fuel_rows="600", fuel_slices="1", slice_total_us="34",
                   slice_peak_us="34", fuel_replaced="False", layout_reused="True")
        full = dict(row, fuel_ready="600", fuel_replaced="True", layout_reused="False")
        partial = dict(row, fuel_replaced="True")
        self.assertIsNone(preparation([{}]))
        self.assertEqual(preparation([row, full, partial]),
                         dict(slices=3, totalUs=102, peakUs=34,
                              rebuild=dict(n=1, done=1, ready=600, rows=600),
                              update=dict(n=1, done=0, ready=512, rows=600)))
        for bad in [{}, dict(row, fuel_ready="601"), dict(row, fuel_slices="0"),
                    dict(row, slice_total_us="33"), dict(row, fuel_replaced="1")]:
            with self.assertRaises(ValueError):
                preparation([row, bad])
