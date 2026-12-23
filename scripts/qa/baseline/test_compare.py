import unittest

from compare import (DAWN, END, Interval, day_profile, groups, intervals, layout_costs,
                     paired_ticks, rebuild_counts, summarize, verify_dispatches)


def trace(points):
    lines = ["frequency\t1000"]
    for frame, (time, tick) in enumerate(points):
        lines.append(f"{frame}\t{time}\t{tick}\t{tick}\t{int((tick + 351) % 768 < 512)}\t0")
    return "\n".join(lines)


class FrameTests(unittest.TestCase):
    def test_steam_pair_requires_matching_depot_and_assemblies_if_either_run_is_pinned(self):
        import json
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from compare import check_steam_pair
        with TemporaryDirectory() as directory:
            control, wildfire = (Path(directory) / role for role in ("control", "wildfire"))
            control.mkdir()
            wildfire.mkdir()
            check_steam_pair(control, wildfire)
            common = dict(branch="experimental", build="123", manifest="234",
                          managedSha256="a"*64, managedCount=345, version="1.1.2.9")
            (control / "steam-build.json").write_text(json.dumps(dict(common, recorder="0.1.0.0")))
            with self.assertRaises(ValueError):
                check_steam_pair(control, wildfire)
            treatment = dict(common, mod="0.1.0.127", probes=10)
            target = wildfire / "steam-build.json"
            target.write_text(json.dumps(treatment))
            check_steam_pair(control, wildfire)
            for change in (dict(branch="public"), dict(build="124"), dict(manifest="235"),
                           dict(managedSha256="b"*64), dict(managedCount=344), dict(version="1.0"),
                           dict(recorder="0.1.0.0")):
                target.write_text(json.dumps({**treatment, **change}))
                with self.subTest(change=change), self.assertRaises(ValueError):
                    check_steam_pair(control, wildfire)

    def test_control_accepts_empty_roots_but_no_other_content(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from compare import verify_control
        with TemporaryDirectory() as directory:
            probe = Path(directory)
            (probe / "Scripts").mkdir()
            (probe / "manifest.json").touch()
            (probe / "Scripts/FrameRecorder.dll").touch()
            extra = probe / "Goods/Water"
            extra.mkdir(parents=True)
            verify_control(probe)
            file = extra / "water.json"
            file.touch()
            with self.assertRaisesRegex(ValueError, "only the recorder"):
                verify_control(probe)
            file.unlink()
            file.symlink_to(probe / "Scripts")
            with self.assertRaisesRegex(ValueError, "No links"):
                verify_control(probe)

    def test_correctness_audits_cannot_be_used_as_frame_baselines(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from compare import audit
        with TemporaryDirectory() as directory:
            folder = Path(directory)
            for marker, kind in [("local-verify", "Projection"), ("audit-fields", "Field")]:
                (folder / marker).touch()
                with self.assertRaisesRegex(ValueError, kind + " audit"):
                    audit(folder, "wildfire")
                (folder / marker).unlink()

    def test_player_run_requires_finished_simulation_without_fire_alerts(self):
        from compare import verify_player_run
        ready = ("wildfire_timberborn_runtime_initialize_completed status=ready width=256\n"
                 "wildfire_timberborn_runtime_ready compatibility_probe_status=compatible degraded_features=none\n")
        log = ready + "wildfire_timberborn_gpu_simulator_disposed tick=172 queued_changes=0\n"
        verify_player_run(ready, log, 172)
        for invalid in (ready, log.replace("172", "171"), log + log):
            with self.assertRaisesRegex(ValueError, "final GPU"):
                verify_player_run(ready, invalid, 172)
        with self.assertRaisesRegex(ValueError, "Unexpected fire"):
            verify_player_run(ready + "wildfire_timberborn_player_fire_alert_updated fire_started=1", log, 172)

    def test_long_frames_measure_frequency_and_wall_time_separately(self):
        from compare import long_frames
        rows = [Interval(50, 0, 0, 0), Interval(100, 0, 5, 2), Interval(30, 5, 6, 1), Interval(20, 6, 7, 0)]
        self.assertEqual(long_frames(rows), dict(perSecond=10, elapsedPercent=75, scheduled=1, withCollection=1))
        self.assertEqual(long_frames(rows[2:]), dict(perSecond=0, elapsedPercent=0, scheduled=0, withCollection=0))

    def test_scheduled_frame_rate_uses_all_wall_time_and_counts_each_frame_once(self):
        from compare import scheduled_frames
        rows = [Interval(30, 0, 0, 0), Interval(25, 0, 5, 0), Interval(24, 5, 7, 0), Interval(21, 7, 7, 0)]
        self.assertEqual(scheduled_frames(rows), dict(n=2, over25=1, over25PerSecond=10))

    def test_native_throughput_includes_idle_frames_and_uses_unrounded_elapsed_time(self):
        # One multi-tick frame and a longer render-only interval.
        series = groups([Interval(10, 0, 2, 0), Interval(30.4, 2, 2, 0)])
        self.assertEqual(49.505, series["all"]["nativeTicksPerSecond"])
        self.assertNotIn("nativeTicksPerSecond", series["ticks"])
        self.assertNotIn("nativeTicksPerSecond", series["idle"])

    def test_speed_boundary_frame_belongs_to_the_old_speed(self):
        from compare import speed_groups
        groups = speed_groups([Interval(10, 0, 96, 0), Interval(30, 96, 96, 0),
                               Interval(20, 96, 192, 0), Interval(15, 192, 288, 0)])
        self.assertEqual([s["n"] for s in groups], [1, 2, 1])
        self.assertEqual([s["ticks"] for s in groups], [96, 96, 96])
        self.assertEqual([s["nativeTicksPerSecond"] for s in groups], [9600, 1920, 6400])
        with self.assertRaisesRegex(ValueError, "Speed transition"):
            speed_groups([Interval(10, 0, 97, 0), Interval(10, 97, 192, 0), Interval(10, 192, 288, 0)])

    def test_local_clock_keeps_the_save_schedule_and_requires_native_progress(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from compare import local_schedule

        # This save begins after work ended. The day 452 schedule would be wrong.
        sample = (trace([(0, 0), (16, 0), (32, 1)]) + "\n").replace("\t1\t0\n", "\t0\t0\n")
        with self.assertRaises(ValueError):
            intervals(sample, end=1)
        self.assertEqual(intervals(sample, end=1, local=True)[-1].last, 1)
        with self.assertRaises(ValueError):
            intervals(sample, end=2, local=True)
        with TemporaryDirectory() as folder:
            p = Path(folder)
            (p / "game.log").write_text("BASELINE local origin=899 speed=1\n")
            (p / "native.tsv").write_text(sample)
            self.assertEqual(local_schedule(p), (899, {0: 0, 1: 0}))
            (p / "native.tsv").write_text(sample.replace("0\t0\t0\t0\t0\t0", "0\t0\t0\t0\t1\t0"))
            with self.assertRaises(ValueError):
                local_schedule(p)

    def test_local_comparison_rejects_different_source_hashes_before_accepting_frames(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory
        from compare import compare

        with TemporaryDirectory() as folder:
            a, b = Path(folder) / "a", Path(folder) / "b"
            a.mkdir()
            b.mkdir()
            (a / "local-source").write_text("1" * 64)
            (b / "local-source").write_text("2" * 64)
            with self.assertRaisesRegex(ValueError, "Different local sources"):
                compare(a, b)

    def test_exact_counterfactual_schedule_and_multi_tick_accounting(self):
        rows = intervals(trace([(0, 0), (16, 0), (32, 1), (132, 2), (148, 3), (248, 5)]), end=5)
        self.assertEqual([r.opportunities for r in rows], [0, 0, 1, 0, 2])
        report = groups(rows)
        self.assertEqual(report["between"]["n"], 2)
        self.assertEqual(report["due"]["n"], 1)
        self.assertEqual(report["scheduled"]["n"], 2)
        self.assertEqual(report["all"]["over100"], 2)
        self.assertEqual(report["all"]["ticks"], 5)
        self.assertEqual(report["all"]["excess"], 100)

    def test_alternating_steps_use_the_same_native_window_with_a_different_schedule(self):
        records = trace([(17 * i, i) for i in range(END + 1)])
        normal, paired = intervals(records), intervals(records, period=6)
        self.assertEqual([r.last for r in normal[:10] if r.opportunities], [2, 4, 5, 7, 9, 10])
        self.assertEqual([r.last for r in paired[:10] if r.opportunities], [2, 4, 6, 8, 10])
        self.assertEqual([normal[-1].step, paired[-1].step], [711, 592])
        self.assertEqual(groups(paired)["morningScheduled"]["n"], 32)
        combined = intervals(trace([(0, 0), (65, 3), (190, 6)]), end=6, period=6)
        self.assertEqual([r.opportunities for r in combined], [1, 2])
        events = "\n".join(f"wildfire_timberborn_dispatch_completed tick={i} elapsed_ms=60" for i in range(1, 4))
        verify_dispatches(combined, events)
        with self.assertRaises(ValueError):
            paired_ticks(normal, paired)

    def test_dawn_boundary_belongs_to_first_shift_interval(self):
        rows = [Interval(16, i-1, i, 0) for i in range(1, END+1)]
        report = groups(rows)
        self.assertEqual(report["scheduled"]["n"], 711)
        self.assertEqual(report["morning"]["ticks"], 64)
        self.assertEqual(report["morningScheduled"]["n"], 39)
        self.assertEqual(report["opening"]["ticks"], DAWN - 1)
        self.assertEqual(report["night"]["ticks"], 256)
        self.assertEqual([h["n"] for h in day_profile(rows)], [32] * 24)

    def test_matching_never_assigns_a_combined_interval_to_individual_ticks(self):
        a = [Interval(17, i-1, i, 0) for i in range(1, 6)]
        b = [Interval(18, 0, 1, 0), Interval(67, 1, 2, 0), Interval(17, 2, 3, 0), Interval(144, 3, 5, 0)]
        paired = paired_ticks(a, b)
        self.assertEqual(paired["between"]["control"]["n"], 2)
        self.assertEqual(paired["due"]["wildfire"]["n"], 1)
        self.assertEqual(paired["due"]["medianDifference"], 50)
        timings = "\n".join(f"wildfire_timberborn_dispatch_completed tick={i} elapsed_ms=60" for i in range(1, 4))
        verify_dispatches(b, timings)
        with self.assertRaises(ValueError):
            verify_dispatches(a, timings)
        with self.assertRaises(ValueError):
            verify_dispatches(b, timings.splitlines()[0])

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

    def test_startup_reuses_only_the_layout_and_still_reconciles(self):
        from startup import opening
        rows = [Interval(60, i-1, i, 0) for i in range(1, 31)]
        log = ("wildfire_owned_runtime_initialized origin=new_world tick=0 width=128\n"
               "Load time: 9800ms (scene index: 2)\nBASELINE start display\n"
               "wildfire_owned_runtime_profile tick=1 layout_change=None layout_reused=True "
               "stationary_reconciled=False scanned_reconciled=False plan_ms=23\n"
               "wildfire_timberborn_step_profile tick=1 dispatch_ms=99 delivery_ms=18\n"
               "wildfire_timberborn_followup_profile tick=1 beavers_ms=12\n")
        self.assertEqual(opening(rows, log, True)["remaining"]["n"], 17)
        cold = log.replace("None", "FirstRead").replace("layout_reused=True", "layout_reused=False")
        self.assertEqual(opening(rows, cold, False)["layout"], "FirstRead")
        for invalid in [cold, log.replace("None", "Membership"), log.replace("True", "False"),
                        log.replace("scanned_reconciled=False", "scanned_reconciled=True"),
                        log.replace("stationary_reconciled=False", "stationary_reconciled=True")]:
            with self.assertRaises(ValueError):
                opening(rows, invalid, True)

    def test_preparation_counts_each_published_copy_once_and_includes_work_before_use(self):
        from compare import preparation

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

    def test_includes_long_updates_and_collections(self):
        result = summarize([Interval(50, 0, 0, 0), Interval(201, 0, 1, 2)])
        self.assertEqual((result["median"], result["p95"], result["gc"], result["slowGc"]), (125.5, 201, 2, 1))

    def test_equal_collection_and_pause_totals_do_not_imply_overlap(self):
        rows = [Interval(250, 1, 2, 0), Interval(199.82, 2, 4, 1), Interval(200, 4, 5, 1)]
        report = summarize(rows)
        self.assertEqual(report["over200"], report["gc"])
        self.assertEqual(report["slowGc"], 2)
        self.assertEqual(report["over200Gc"], 1)
        self.assertEqual(report["excess100"], 349.8)

    def test_rejects_partial_recordings_and_clock_drift(self):
        valid = trace([(0, 0), (16, 1), (37, 2)])
        for bad in [trace([(0, 0), (16, 1)]), valid.replace("37", "16"),
                    valid.replace("\n1\t", "\n3\t"), valid.replace("\t2\t2\t1\t", "\t2\t5\t1\t"),
                    valid.replace("\t2\t2\t1\t", "\t2\t2\t0\t")]:
            with self.assertRaises(ValueError):
                intervals(bad, end=2)
