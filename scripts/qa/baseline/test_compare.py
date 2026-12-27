import unittest

from compare import (DAWN, END, Interval, day_profile, groups, intervals,
                     paired_ticks, summarize, verify_dispatches)


def trace(points):
    lines = ["frequency\t1000"]
    for frame, (time, tick) in enumerate(points):
        lines.append(f"{frame}\t{time}\t{tick}\t{tick}\t{int((tick + 351) % 768 < 512)}\t0")
    return "\n".join(lines)


class FrameTests(unittest.TestCase):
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
        events = "\n".join(f"wildfire_timberborn_step_profile tick={i} dispatch_ms=60\n"
                           f"wildfire_timberborn_dispatch_completed tick={i} elapsed_ms=60" for i in range(1, 4))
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
        timings = "\n".join(f"wildfire_timberborn_step_profile tick={i} dispatch_ms=60\n"
                           f"wildfire_timberborn_dispatch_completed tick={i} elapsed_ms=60" for i in range(1, 4))
        verify_dispatches(b, timings)
        with self.assertRaises(ValueError):
            verify_dispatches(a, timings)
        with self.assertRaises(ValueError):
            verify_dispatches(b, timings.splitlines()[0])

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
                        log.replace("scanned_reconciled=False", ""),
                        log.replace("scanned_reconciled=False", "scanned_reconciled=True"),
                        log.replace("stationary_reconciled=False", "stationary_reconciled=True")]:
            with self.assertRaises(ValueError):
                opening(rows, invalid, True)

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
