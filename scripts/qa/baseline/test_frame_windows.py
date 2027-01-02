import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from presentation import CpuFrame
from frame_windows import (Window, build_comparison, by_speed, complete_pairs, measure, pacing,
                           paired_sweep, read, scheduled_shifts, stalls_by_cost, steady_pacing, summary)


def sweep(durations):
    return [Window(t, t % 5 in (0, 2, 4), (16,), durations.get(t, (16,))) for t in range(1, 288)]


def no_phase_change():
    return [dict(due=t % 5 in (0, 2, 4), regularToScheduling=0) for t in range(1, 289)]


class FrameWindowsTests(unittest.TestCase):
    def setUp(self):
        self.trace = "frequency\t1000\n" + "\n".join(
            f"{i+20}\t{stamp}\t{(i+1)//2}\t{(i+1)//2}\t1\t0"
            for i, stamp in enumerate([0, 25, 32, 48, 64, 80]))
        self.frames = "20 0 10000\n21 20 16000\n22 20 16000\n23 22 33000\n24 22 16000\n25 24 16000"

    def test_separates_callback_skew_from_engine_frames_and_omits_incomplete_tick(self):
        rows = measure(self.trace, self.frames, 3)
        self.assertEqual([w.tick for w in rows], [1, 2])
        self.assertEqual(rows[0].callbacks, (25, 7))
        self.assertEqual(rows[0].frames, (16, 16))
        self.assertFalse(rows[0].due)
        self.assertTrue(rows[1].due)
        self.assertEqual(summary(rows[1:])["unity"]["over25"], 1)
        self.assertEqual(summary(rows[1:])["callbacks"]["over25"], 0)

    def test_tick_before_callback_uses_following_delta(self):
        frames = self.frames.replace(" 20 ", " 21 ").replace(" 22 ", " 23 ").replace(" 24 ", " 25 ")
        rows = measure(self.trace, frames, 3)
        self.assertEqual(rows[0].frames, (16, 33))
        self.assertEqual(rows[1].frames, (16, 16))

    def test_distinguishes_long_tick_frames_from_delayed_and_repeated_skips(self):
        rows = [Window(i, True, (16,), frames) for i, frames in enumerate(
            [(25, 16), (16, 33, 50), (30, 16, 40), (16,)])]
        engine = summary(rows)["unity"]
        self.assertEqual(engine["over25"], 3)
        self.assertEqual(engine["tickFrameOver25"], 2)
        self.assertEqual(engine["laterOnlyOver25"], 1)
        self.assertEqual(engine["intervalsOver25"], 5)
        self.assertEqual(engine["excess25Ms"], 53)

    def test_counts_first_slow_frame_after_the_tick_once_per_window(self):
        frames = [(16,), (25, 50), (16, 25, 50), (16, 16, 33), (16, 16)]
        rows = [Window(i, True, (50,), durations) for i, durations in enumerate(frames)]
        engine = summary(rows)["unity"]
        self.assertEqual(engine["over25"], 3)
        self.assertEqual(engine["tickFrameOver25"], 1)
        self.assertEqual(engine["laterOnlyOver25"], 2)
        self.assertEqual(engine["nextFrameFirstOver25"], 1)
        self.assertEqual(engine["nextFrameOver25"], 2)
        self.assertEqual(engine["intervalsOver25"], 5)

    def test_next_frame_skip_checks_only_the_callback_gap_enclosing_the_tick(self):
        # Both clocks have a long interval in every window. Only the
        # first has a delayed Unity skip and a long gap around the tick.
        rows = [
            Window(1, True, (25, 16), (16, 25)),
            Window(2, True, (16, 33), (16, 33)),
            Window(3, True, (32, 16), (25, 33)),
            Window(4, True, (26, 16, 16), (16, 16, 33)),
        ]
        stats = summary(rows)["unity"]
        self.assertEqual(stats["nextFrameFirstOver25"], 2)
        self.assertEqual(stats["nextFrameFirstWithSlowTickGap"], 1)

    def test_first_long_frame_by_clock_uses_the_same_complete_window(self):
        def sample(unity, cpu):
            return Window(1, True, (33,), unity, cpu_frames=cpu)

        rows = [sample((16, 16, 16, 25), (25, 26, 16, 16)),
                sample((16, 25), (25, 16)),
                sample((25, 26), (24.9999, 25)),
                sample((16, 25), (16, 25)),
                sample((16,), (25,)), sample((25,), (16,)),
                sample((16,), (16,)), sample((25, 16), (25,))]
        self.assertEqual(summary(rows)["firstOver25"],
                         dict(count=7, neither=1, cpuOnly=1, unityOnly=1, sameFrame=1,
                              cpuFirst=2, unityFirst=1, medianFramesAfterCpu=2))
        self.assertNotIn("firstOver25", summary([rows[-1]]))

    def test_opening_six_shows_the_spread_hidden_by_a_peak_cutoff(self):
        # Both clocks total 108 ms at the median. Only Unity shows two clusters.
        steady = (16, 17, 17, 16, 17, 17)
        rows = [Window(i, True, (24, *steady[1:], 60), (first, *steady[1:], 60))
                for i, first in enumerate((16, 16, 32, 32))]
        rows.append(Window(4, True, (100,) * 5, (100,) * 5))
        report = summary(rows)
        self.assertEqual(report["callbacks"]["openingSix"],
                         dict(count=4, p25Ms=108, medianMs=108, p75Ms=108))
        self.assertEqual(report["unity"]["openingSix"],
                         dict(count=4, p25Ms=100, medianMs=108, p75Ms=116))
        self.assertEqual(report["callbacks"]["over25"], 5)

    def test_opening_six_respects_each_clock_boundary(self):
        row = Window(1, False, (16,) * 6, (16,) * 5)
        report = summary([row])
        self.assertEqual(report["callbacks"]["openingSix"],
                         dict(count=1, p25Ms=96, medianMs=96, p75Ms=96))
        self.assertNotIn("openingSix", report["unity"])

    def test_elapsed_time_distinguishes_a_persistent_delay_from_catch_up(self):
        steady = (17, 16, 17, 17, 16, 17)
        late = (29, *steady[1:])
        recovered = (29, 16, 5, *steady[3:])
        rows = [Window(i, True, (16,), unity, cpu_frames=cpu)
                for i, (unity, cpu) in enumerate([(steady, late), (steady, recovered),
                                                  (late, steady), (late, late)])]
        short, long = summary(rows)["elapsed60Hz"]
        self.assertEqual(short, dict(frames=2, count=4, medianCpuMs=45, medianUnityMs=39,
                                     both=1, cpuOnly=2, unityOnly=1))
        self.assertEqual(long, dict(frames=6, count=4, medianCpuMs=106, medianUnityMs=106,
                                    both=1, cpuOnly=1, unityOnly=1))

    def test_elapsed_time_requires_each_prefix_on_both_clocks_and_uses_raw_totals(self):
        rows = [Window(1, True, (16,), (25, 16.667, 16), cpu_frames=(25, 16.6666)),
                Window(2, False, (16,), (50,), cpu_frames=(50,))]
        self.assertEqual(summary(rows)["elapsed60Hz"],
                         [dict(frames=2, count=1, medianCpuMs=41.667, medianUnityMs=41.667,
                               both=0, cpuOnly=0, unityOnly=1)])
        self.assertNotIn("elapsed60Hz", summary(rows[1:]))
        self.assertNotIn("elapsed60Hz", summary(measure(self.trace, self.frames, 3)))

    def test_delayed_cpu_timings_follow_tick_frame_even_when_tick_follows_update(self):
        # CPU frame 20 takes 25 ms. Its timing arrives on frame 22.
        # Unity first reports a long delta for frame 21, on frame 22.
        with TemporaryDirectory() as root:
            folder = Path(root)
            timing = ["frequency 1000"]
            starts = [68, 84, 100, 125, 141, 157]
            for i, start in enumerate(starts):
                timing.append(f"{20+i} {start} {start+5} {25 if start == 100 else 16} 1 2 3")
            (folder / "presentation").write_text("1")
            (folder / "presentation.tsv").write_text("\n".join(timing))
            native = ["frequency\t1000"]
            for i, stamp in enumerate((100, 125, 141, 157, 173, 189)):
                tick = (i + 1) // 2
                native.append(f"{i+20}\t{stamp}\t{tick}\t{tick}\t1\t0")
            (folder / "native.tsv").write_text("\n".join(native))
            (folder / "unity.tsv").write_text(self.frames.replace("22 20 16000", "22 20 25000"))
            windows = read(folder, 3)
        self.assertEqual(windows[0].cpu_frames, (25, 16))
        self.assertEqual(windows[0].frames, (16, 25))
        self.assertEqual(summary(windows)["firstOver25"]["cpuFirst"], 1)
        self.assertNotIn("firstOver25", summary(measure(self.trace, self.frames, 3)))

    def test_rejects_shifted_ticks_invalid_deltas_and_incomplete_recordings(self):
        for bad in ("19 20 16000", "21 22 16000", "21 20 0", "21 18 16000", ""):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                measure(self.trace, self.frames.replace("21 20 16000\n", bad + "\n" if bad else ""), 3)

    def test_four_frames_before_tick_exclude_both_ticks_in_either_callback_order(self):
        # The second tick is on frame 31. Frames 27..30 have a median offset of 9 ms.
        for after_update in (False, True):
            callbacks, frames = ["frequency\t1000"], []
            start = 0
            for i in range(18 + int(after_update)):
                tick = (i + 1 - int(after_update)) // 6
                duration = 33 if i == 9 else 16
                start += duration
                now = start + {7: 5, 8: 8, 9: 10, 10: 11}.get(i, 0)
                callbacks.append(f"{20+i}\t{now}\t{tick}\t{tick}\t1\t0")
                frames.append(f"{20+i} {19 + 6*tick if tick else 0} {duration*1000}")
            rows = measure("\n".join(callbacks), "\n".join(frames), 3)
            self.assertEqual([w.prior_phase for w in rows], [0, 9])
        self.assertIsNone(measure(self.trace, self.frames, 3)[1].prior_phase)

    def test_elapsed_clock_shift_does_not_imply_later_update_inside_cpu_frame(self):
        # Timings reach us two frames late. The game clock drops 8 ms on
        # frame 12. CPU frames stay steady and Update moves only 0.25 ms.
        with TemporaryDirectory() as root:
            folder = Path(root)
            callbacks, frames, timings = ["frequency\t1000000"], [], ["frequency 1000"]
            for i in range(31):
                frame = 100 + i
                tick = i // 6
                offset = 500 if i < 13 else 750
                callbacks.append(f"{frame}\t{frame * 16000 + offset}\t{tick}\t{tick}\t1\t0")
                frames.append(f"{frame} {99 + 6 * tick if tick else 0} {8000 if i == 13 else 16000}")
                start = (frame - 2) * 16
                timings.append(f"{frame} {start} {start + 20} 16 3 2 11")
            for name, lines in [("native", callbacks), ("unity", frames), ("presentation", timings)]:
                (folder / f"{name}.tsv").write_text("\n".join(lines))
            (folder / "presentation").write_text("1")
            windows = read(folder, 5)
        later, = [g for g in scheduled_shifts(windows) if g["shift"] == "later"]
        self.assertEqual(later["medianChangeMs"], 8.25)
        self.assertEqual(later["medianUpdateShiftMs"], 0.25)
        self.assertEqual(later["updatePairs"], 1)
        self.assertEqual(later["count"], 1)

    def test_incomplete_cpu_timing_tail_cannot_supply_a_partial_prior_median(self):
        callbacks, frames = ["frequency\t1000"], []
        for i in range(19):
            tick = i // 6
            callbacks.append(f"{i}\t{i * 16}\t{tick}\t{tick}\t1\t0")
            frames.append(f"{i} {tick * 6 - 1 if tick else 0} 16000")
        windows = measure("\n".join(callbacks), "\n".join(frames), 3, cpu=[CpuFrame(16, 0.5)] * 10)
        self.assertEqual(windows[0].prior_update_ms, 0.5)
        self.assertIsNone(windows[1].prior_update_ms)
        self.assertEqual(windows[1].prior_phase, 0)

    def test_shift_uses_previous_scheduled_tick_and_never_bridges_a_missing_phase(self):
        def row(tick, phase, ms, due=True):
            return Window(tick, due, (16,), (ms, 40), phase)

        rows = [row(1, 0, 16), row(2, 100, 16, False), row(3, 9, 25), row(4, -1, 16),
                row(5, 4, 16), row(6, None, 26), row(7, 12, 32)]
        groups = scheduled_shifts(rows)
        self.assertCountEqual([(g["shift"], g["count"], g["medianChangeMs"], g["tickFrameOver25"]) for g in groups],
                              [("earlier", 1, -10, 0), ("within5ms", 1, 5, 0), ("later", 1, 9, 1)])
        for group in groups:
            self.assertEqual(group["over25"], 1)
            self.assertEqual(group["nextFrameOver25"], 1)
            self.assertEqual(group["nextFrameFirstOver25"], 1 - group["tickFrameOver25"])

    def test_prior_shift_counts_a_late_skip_without_borrowing_the_next_tick(self):
        frames = [(30,), (16,), (16, 16, 25), (25, 33), (16, 25)]
        rows = [Window(i, True, (50,), times, 0) for i, times in enumerate(frames)]
        group, = scheduled_shifts(rows)
        self.assertEqual(group["count"], 4)
        self.assertEqual(group["over25"], 3)
        self.assertEqual(group["tickFrameOver25"], 1)
        self.assertEqual(group["laterOnlyOver25"], 2)
        self.assertEqual(group["nextFrameOver25"], 2)
        self.assertEqual(group["nextFrameFirstOver25"], 1)

    def test_pacing_keeps_all_frames_in_order_across_scheduled_and_other_ticks(self):
        windows = [
            Window(1, False, (90,), (16, 25, 34)),
            Window(2, True, (5,), (16, 16)),
            Window(3, False, (130,), (16, 26, 16)),
        ]
        # Starts at 16, 41 and 123 ms. Two of these fall within one tick.
        self.assertEqual(pacing(windows), dict(elapsedMs=165, intervalsOver25=3, over25PerSecond=18.182,
                                               medianStartGapMs=53.5, longestUnder25Ms=48))

    def test_pacing_distinguishes_an_isolated_pause_from_continuous_skipping(self):
        quiet = Window(1, False, (30,), (16, 17))
        single = Window(2, True, (15,), (30, 18))
        self.assertIsNone(pacing([quiet])["medianStartGapMs"])
        self.assertEqual(pacing([quiet])["longestUnder25Ms"], 33)
        self.assertIsNone(pacing([quiet, single])["medianStartGapMs"])
        self.assertEqual(pacing([single, Window(3, False, (30,), (16, 17))])["longestUnder25Ms"], 51)
        with self.assertRaisesRegex(ValueError, "contiguous"):
            pacing([quiet, Window(3, False, (16,), (16,))])

    def test_sweep_omits_speed_changes_and_keeps_scheduled_ticks_in_their_group(self):
        rows = [Window(tick, tick * 3 // 5 > (tick - 1) * 3 // 5, (16,), (70 if tick % 96 == 0 else 16,), 0.0)
                for tick in range(1, 288)]
        groups = by_speed(rows)
        self.assertEqual([r["scheduled"]["count"] for r in groups], [57, 57, 57])
        for row in groups:
            self.assertEqual(row["scheduled"]["count"] + row["between"]["count"], 95)
            self.assertEqual(row["scheduledByPriorShift"][0]["count"], 56)
            self.assertEqual(row["pacing"]["intervalsOver25"], 0)
            self.assertEqual(row["pacing"]["elapsedMs"], 95 * 16)
            self.assertEqual(row["scheduled"]["unity"]["over25"] + row["between"]["unity"]["over25"], 0)
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            by_speed(rows[:-1])

    def test_between_step_pacing_keeps_opening_callback_gaps_separate_from_later_frames(self):
        rows = sweep({3: (40,), 11: (16, 25, 30), 12: (40,), 96: (50,), 97: (40,)})
        # At speed one only ticks 3, 6 and 8 qualify in the opening sample.
        for tick, gap in [(1, 80), (3, 24), (4, 90), (6, 26), (8, 25), (11, 50)]:
            old = rows[tick - 1]
            rows[tick - 1] = Window(tick, old.due, (gap, 100), old.frames)
        first, second, third = by_speed(rows)
        self.assertEqual(first["betweenStepPacing"],
                         dict(openingTicks=3, medianOpeningGapMs=25, laterTicks=34, laterOver25=1))
        for row in (second, third):
            self.assertEqual(row["betweenStepPacing"]["medianOpeningGapMs"], 16)
            self.assertEqual(row["betweenStepPacing"]["laterOver25"], 0)
            self.assertEqual(row["betweenStepPacing"]["laterTicks"], 34)

    def test_steady_pacing_counts_relative_spikes_at_each_speed_after_startup(self):
        # Scheduled frames outnumber the others. Only the between-step frames
        # set the reference. Exclude startup and both sides of speed changes.
        durations = {t: (10,) if t % 5 in (0, 2, 4) else (8,) for t in range(1, 96)}
        durations.update({t: (60,) for t in (1, 2, 96, 97, 98, 192, 193, 194)})
        durations.update({3: (12,), 4: (11.998, 12, 26), 99: (20,)})
        first, second, third = by_speed(sweep(durations))
        # Spike starts at 0, 23.998 and 35.998 ms, including two within tick 4.
        self.assertEqual(first["steadyPacing"], dict(betweenMedianMs=8, intervalsOver25=1, spikes=3,
                                                      scheduledSpikes=2, medianSpikeGapMs=17.999))
        self.assertEqual(first["pacing"]["intervalsOver25"], 3)
        for row in (second, third):
            self.assertEqual(row["steadyPacing"], dict(betweenMedianMs=16, intervalsOver25=0, spikes=0,
                                                        scheduledSpikes=0, medianSpikeGapMs=None))

    def test_spike_threshold_weights_frames_and_retains_half_microsecond_median(self):
        # Only 12.001 clears 1.5 × 8.0005. Taking the median of each
        # window first would overweight the single 10 ms frame.
        stats = steady_pacing([Window(1, False, (8,), (8, 8, 8.001)),
                               Window(2, True, (12,), (12, 12.001)),
                               Window(3, False, (10,), (10,))])
        self.assertEqual(stats["betweenMedianMs"], 8.0005)
        self.assertEqual(stats["spikes"], 1)
        self.assertIsNone(stats["medianSpikeGapMs"])

    def test_phase_cost_uses_whole_window_and_excludes_speed_changes(self):
        def active(t):
            return t * 3 // 5 != (t - 1) * 3 // 5

        def recording(slow):
            return [Window(t, active(t), (16,), (17, 25 if t in slow else 16)) for t in range(1, 288)]

        a, b = recording({2, 4}), recording({4, 5, 96, 192})
        deltas = [dict(due=active(t), regularToScheduling=7.999) for t in range(1, 289)]
        deltas[1]["regularToScheduling"] = -0.01
        deltas[4]["regularToScheduling"] = 8
        self.assertEqual(stalls_by_cost(complete_pairs(a, b, deltas)), [
            dict(fromMs=-1, count=1, controlOnly=1, wildfireOnly=0, both=0, neither=0),
            dict(fromMs=7, count=169, controlOnly=0, wildfireOnly=0, both=1, neither=168),
            dict(fromMs=8, count=1, controlOnly=0, wildfireOnly=1, both=0, neither=0),
        ])
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            stalls_by_cost(complete_pairs(a, b, deltas[:-1]))
        deltas[1]["due"] = False
        with self.assertRaisesRegex(ValueError, "Misaligned"):
            stalls_by_cost(complete_pairs(a, b, deltas))

    def test_compares_builds_before_pooling_and_keeps_new_skips_distinct(self):
        def recording(slow):
            return [Window(t, t * 3 // 5 != (t - 1) * 3 // 5, (16,), (16, 25 if t in slow else 16))
                    for t in range(1, 288)]

        old, new = recording({2, 4, 5, 96}), recording({1, 4, 7, 192})
        changes = [dict(due=w.due, regularToScheduling=-1 if w.tick < 192 else 3) for w in old]
        report = build_comparison(old, new, changes + [dict(due=False, regularToScheduling=9)])
        self.assertEqual(report["between"]["all"]["count"], 114)
        self.assertEqual(report["between"]["all"]["currentOnlyOver25"], 1)
        result = report["scheduled"]
        self.assertEqual(result["all"], dict(count=171, medianChangeMs=-1, faster=114,
                         medianPeakChangeMs=0, previousOver25=3, currentOver25=2,
                         previousOnlyOver25=2, currentOnlyOver25=1,
                         tickToLaterOver25=0, laterToTickOver25=0,
                         severity60Hz=dict(previous=0, current=0, previousOnly=0, currentOnly=0,
                                           splitToSingle=0, singleToSplit=0)))
        self.assertEqual([row["count"] for row in result["bySpeed"]], [57] * 3)
        self.assertEqual([row["medianChangeMs"] for row in result["bySpeed"]], [-1, -1, 3])

    def test_distinguishes_a_split_delay_from_a_higher_peak_at_the_same_tick(self):
        # At ticks 2 and 4, two slower frames trade places with a single
        # higher peak. Tick 5 exceeds the single-frame band. Tick 10
        # still has two long intervals. Neither is a clean swap.
        old = sweep({2: (25, 41.666), 4: (16, 41.667), 5: (33, 33), 7: (50,),
                     9: (50,), 10: (33, 33), 1: (50,), 96: (50,)})
        new = sweep({2: (16, 49.999), 4: (33, 16, 33), 5: (58.334,), 7: (33,),
                     9: (50, 50), 10: (25, 50), 192: (50,)})
        report = build_comparison(old, new, None)
        expected = dict(previous=3, current=4, previousOnly=2, currentOnly=3,
                        splitToSingle=1, singleToSplit=1)
        self.assertEqual(report["scheduled"]["all"]["severity60Hz"], expected)
        self.assertEqual(report["scheduled"]["bySpeed"][0]["severity60Hz"], expected)
        self.assertEqual(report["between"]["all"]["severity60Hz"]["previous"], 1)
        self.assertEqual(summary(new)["unity"]["severe60Hz"], 5)

    def test_same_tick_can_stay_slow_while_the_first_slow_frame_moves(self):
        old = sweep({2: (25, 33), 4: (16, 25), 5: (25,), 96: (16, 25)})
        new = sweep({2: (16, 16, 40), 4: (27, 29), 5: (25, 50), 96: (26,)})
        report = build_comparison(old, new, no_phase_change())["scheduled"]
        for row in (report["all"], report["bySpeed"][0]):
            self.assertEqual(row["tickToLaterOver25"], 1)
            self.assertEqual(row["laterToTickOver25"], 1)
            self.assertEqual(row["previousOnlyOver25"] + row["currentOnlyOver25"], 0)
            self.assertEqual(row["previousOver25"], 3)

    def test_tracks_the_first_slow_window_until_the_next_scheduled_tick(self):
        # Tick 2 moves into tick 3. Tick 6 moves into tick 5. Tick 7
        # stays slow in both, even with repeated skips on tick 8.
        old = sweep({2: (16, 25), 6: (33,), 7: (25,), 8: (35, 33), 9: (26,)})
        new = sweep({3: (16, 16, 25), 5: (25, 30), 6: (33,), 7: (16, 27), 10: (33,)})
        report = build_comparison(old, new, no_phase_change())["firePeriods"]
        self.assertEqual(report["all"], dict(count=168, twoTickPeriods=111,
                         previousOver25=4, currentOver25=4, previousOnlyOver25=1, currentOnlyOver25=1,
                         scheduledToBetweenOver25=1, betweenToScheduledOver25=1))
        self.assertEqual([r["count"] for r in report["bySpeed"]], [56, 56, 56])
        self.assertEqual([r["previousOver25"] for r in report["bySpeed"]], [4, 0, 0])

    def test_periods_never_cross_speeds_or_use_an_unclosed_final_step(self):
        # The first speed starts off cadence. The last scheduled tick at
        # each speed cannot start a period. It closes the previous one.
        omitted = {1, 95, 96, 190, 191, 192, 193, 287}
        report = build_comparison(sweep({}), sweep({t: (50,) for t in omitted}), no_phase_change())
        self.assertEqual(report["firePeriods"]["all"]["currentOver25"], 0)
        self.assertGreater(report["scheduled"]["all"]["currentOver25"], 0)

    def test_control_and_player_match_the_same_period_despite_different_frame_counts(self):
        def record(root, name, frames, slow_tick, offset=0):
            folder = root / name
            folder.mkdir()
            trace, unity = ["frequency\t1000"], []
            for i in range(288 * frames + 1):
                tick = i // frames
                trace.append(f"{i}\t{i * 16}\t{tick}\t{tick}\t1\t0")
                # Unity reports the previous frame. Speed transitions must never win.
                duration = 16000
                if i == frames * slow_tick + offset + 1:
                    duration = 25000
                if i == frames * 96 + 1:
                    duration = 90000
                unity.append(f"{i} {tick * frames} {duration}")
            (folder / "native.tsv").write_text("\n".join(trace))
            (folder / "unity.tsv").write_text("\n".join(unity))
            return folder

        with TemporaryDirectory() as root:
            control = record(Path(root), "control", 3, 2)
            player = record(Path(root), "player", 2, 3, offset=1)
            report = paired_sweep(control, player, no_phase_change())
            self.assertEqual(report["scheduledByAddedMs"][0]["controlOnly"], 1)
            peaks = report["peakWindows"]
            self.assertEqual([(p["speed"], p["tick"]) for p in peaks], [(1, 2), (1, 3), (2, 97), (3, 193)])
            self.assertEqual(peaks[0]["control"]["frameOffset"], 0)
            self.assertFalse(peaks[1]["due"])
            self.assertEqual(peaks[1]["control"]["peakMs"], 16)
            self.assertEqual(peaks[1]["wildfire"], dict(peakMs=25, frameOffset=1, tickFrameMs=16, tickGapMs=16))
            periods = report["firePeriods"]["all"]
            self.assertEqual(periods["scheduledToBetweenOver25"], 1)
            self.assertEqual(periods["previousOnlyOver25"] + periods["currentOnlyOver25"], 0)

    def test_only_pairs_recorders_using_the_same_clocks(self):
        with TemporaryDirectory() as root:
            a, b = Path(root) / "a", Path(root) / "b"
            a.mkdir()
            b.mkdir()
            self.assertIsNone(paired_sweep(a, b, []))
            (a / "unity.tsv").touch()
            with self.assertRaisesRegex(ValueError, "Mixed Unity"):
                paired_sweep(a, b, [])
