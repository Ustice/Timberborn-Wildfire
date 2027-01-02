import unittest
from dataclasses import replace
from pathlib import Path
from tempfile import TemporaryDirectory

from compare import compare_local
from presentation import align, aligned_cpu_frames, brackets, compare_frames, measurements, present_pairs, summarize_group


class PresentationTests(unittest.TestCase):
    # Frame 103 is the sampled tick. Its end falls between Present calls
    # for 101 and 102. Timings reach the recorder two frames late.
    def setUp(self):
        self.trace = "frequency 1000000\n" + "\n".join(
            f"{frame} {frame * 16000 + 500} 0 0 1 0" for frame in range(100, 109))
        self.rows = ["frequency 1000"]
        for frame in range(98, 107):
            present = frame * 16 + (30 if frame == 102 else 20)
            self.rows.append(f"{frame + 2} {frame * 16} {present} 16 3 2 11")
        self.tick = "4 1649000 1650000 1651000 2000 103 1653000 1658000"

    def measure(self):
        return list(measurements(self.trace, "\n".join(self.rows), self.tick))

    def sample(self):
        row, = brackets(self.trace, "\n".join(self.rows), self.tick)
        return row

    def test_present_gap_uses_call_timestamps_while_wait_and_gpu_use_tick_frame(self):
        self.rows[6] = self.rows[6].replace("16 3 2 11", "16 5 4 17")
        (tick, sample, gap, offset), = self.measure()
        self.assertEqual((tick, sample.retrieved, sample.wait_ms, sample.gpu_ms), (4, 105, 5, 17))
        self.assertEqual((gap, offset), (26, -1))

    def test_cpu_split_uses_the_precise_end_callback_and_preceding_cpu_frame_wait(self):
        # Retrieval is delayed. The previous CPU frame reports a distinct wait.
        self.rows[5] = self.rows[5].replace("16 3", "16 7")
        self.tick = self.tick.replace("1658000", "1658250")
        row = self.sample()
        self.assertEqual((row.prior_wait_ms, row.to_end_ms, row.after_end_ms), (7, 10.25, 5.75))

    def tick_frames(self, *timings):
        base = self.sample()
        return [replace(base, tick=tick, timing=replace(base.timing, frame_ms=cpu),
                        to_end_ms=end, after_end_ms=cpu - end)
                for tick, (cpu, end) in enumerate(timings, 3)]

    def test_paired_frame_costs_include_ticks_that_stay_on_the_same_side_of_25_ms(self):
        previous = self.tick_frames((30, 20), (36, 18), (16, 10), (16, 10))
        current = self.tick_frames((30, 15), (27, 19), (17, 11), (15, 9))
        changes = [dict(speed=1, due=i != 6, regularToScheduling=i) for i in range(1, 7)]
        report = compare_frames(previous, current, changes)
        self.assertEqual(report["cpuFrameCrossings"], [])
        off, due = report["cpuFramePairs"]
        self.assertEqual((off["due"], off["count"], off["medianChangeMs"]["cpuFrame"]), (False, 1, -1))
        self.assertEqual((due["speed"], due["due"], due["count"]), (1, True, 3))
        change = due["medianChangeMs"]
        self.assertEqual((change["startToEndCallback"], change["endCallbackToNextFrame"]), (1, 0))
        self.assertEqual((change["regularToScheduling"], change["cpuFrame"]), (4, 0))

    def test_crossings_pair_before_taking_medians_and_separate_both_directions(self):
        previous = self.tick_frames((24.9999, 12), (16, 8), (16, 13), (27, 12), (25, 15), (16, 12))
        current = self.tick_frames((25, 10), (27, 9), (28, 13), (16, 8), (26, 18), (16, 13))
        changes = [dict(speed=1, due=i != 6, regularToScheduling=i) for i in range(1, 9)]
        self.assertEqual(compare_frames(previous, previous, changes)["cpuFrameCrossings"], [])
        groups = compare_frames(previous, current, changes)["cpuFrameCrossings"]
        self.assertEqual(len(groups), 2)
        slow = next(g for g in groups if g["due"])
        self.assertEqual(slow, dict(speed=1, due=True, slowIn="current", count=3,
                                    medianChangeMs=dict(priorFrameWait=0, tickFrameWait=0,
                                                        gpuFrame=0, presentGap=0, regularToScheduling=4,
                                                        startToEndCallback=0, endCallbackToNextFrame=10,
                                                        cpuFrame=11)))
        faster = next(g for g in groups if not g["due"])
        self.assertEqual((faster["slowIn"], faster["medianChangeMs"]["cpuFrame"]), ("previous", -11))

    def test_crossings_keep_tick_wait_separate_from_prior_wait_and_present_gap(self):
        base = self.sample()
        changes = [dict(speed=1, due=False, regularToScheduling=0)] * base.tick

        def sample(cpu, wait, prior, gpu, gap):
            timing = replace(base.timing, frame_ms=cpu, wait_ms=wait, gpu_ms=gpu)
            return replace(base, timing=timing, prior_wait_ms=prior, gap=gap,
                           after_end_ms=cpu - base.to_end_ms)

        slow = sample(cpu=27, wait=11, prior=1, gpu=12, gap=22)
        fast = sample(cpu=17, wait=3, prior=6, gpu=14, gap=23)
        for before, after, sign in [(fast, slow, 1), (slow, fast, -1)]:
            group, = compare_frames([before], [after], changes)["cpuFrameCrossings"]
            delta = group["medianChangeMs"]
            self.assertEqual(delta["priorFrameWait"], -5 * sign)
            self.assertEqual(delta["tickFrameWait"], 8 * sign)
            self.assertEqual(delta["gpuFrame"], -2 * sign)
            self.assertEqual(delta["presentGap"], -sign)

    def test_crossings_reject_different_ticks_or_unpaired_samples(self):
        frame = self.sample()
        with self.assertRaisesRegex(ValueError, "tick"):
            compare_frames([frame], [replace(frame, tick=5)], [])
        with self.assertRaises(ValueError):
            compare_frames([frame], [], [])

    def pairs(self):
        return present_pairs(list(brackets(self.trace, "\n".join(self.rows), self.tick)))

    def test_following_gap_starts_at_the_actual_next_call_even_when_rendering_lags(self):
        # Calls at 1636, 1662, 1668. The delayed gap is followed by a short one.
        self.tick += "\n5 1681000 1682000 1683000 2000 105 1684000 1685000"
        self.assertEqual(self.pairs(), dict(count=1, medianMs=32, firstOver25=1,
                                           medianGapAfterLongMs=6, medianPairStartingLongMs=32))

    def test_pairs_stop_before_the_next_singleton_even_when_it_changes_speed(self):
        # Equal timestamps count as overlap, one microsecond later does not.
        self.tick = self.tick.replace("4 ", "95 ", 1) + "\n96 1668000 1669000 1670000 2000 104 1671000 1672000"
        self.assertEqual(self.pairs()["count"], 0)
        self.assertEqual(len(self.measure()), 1)
        self.tick = self.tick.replace("1668000", "1668001")
        self.assertEqual(self.pairs()["count"], 1)

    def test_unobserved_next_call_or_missing_next_tick_leaves_only_single_gap_metrics(self):
        self.assertIsNone(self.pairs()["medianMs"])
        # Shorten the trace so the call after the callback is the last one.
        self.rows = self.rows[:8]
        self.trace = "\n".join(self.trace.splitlines()[:8])
        self.rows[-3] = self.rows[-3].replace("1662", "1657")
        self.rows[-2] = self.rows[-2].replace("1668", "1658")
        self.tick = self.tick.replace("4 ", "95 ", 1) + "\n96 1681000 1682000 1683000 2000 105 1684000 1685000"
        self.assertIsNone(self.pairs()["medianMs"])
        self.assertEqual(len(self.measure()), 1)

    def test_pair_median_uses_per_tick_sums_and_unrounded_cutoff(self):
        base = self.sample()

        def sample(first, second):
            return replace(base, gap=first, following=second)

        pairs = present_pairs([sample(25, 18), sample(29, 19), sample(40, 2),
                               sample(24.9999, 1), sample(38, None)])
        self.assertEqual(pairs, dict(count=4, medianMs=42.5, firstOver25=3,
                                     medianGapAfterLongMs=18, medianPairStartingLongMs=43))

    def test_identical_slow_counts_can_cover_different_ticks(self):
        base = self.sample()

        def sample(cpu, gap):
            return replace(base, timing=replace(base.timing, frame_ms=cpu), gap=gap)

        group = summarize_group([sample(25, 20), sample(16, 25), sample(30, 26), sample(16, 16)])
        self.assertEqual(group["cpuFrameOver25"], 2)
        self.assertEqual(group["presentGapOver25"], 2)
        self.assertEqual(group["bothOver25"], 1)

    def test_excludes_opening_and_speed_changes_including_last_partial_window(self):
        self.tick = "\n".join(str(i) + self.tick[1:] for i in (1, 2, 4, 96, 192, 288))
        self.assertEqual([row[0] for row in self.measure()], [4])

    def test_missing_delayed_frame_or_incompatible_clock_fails(self):
        for frame in (107, 120):
            with self.subTest(frame=frame), self.assertRaisesRegex(ValueError, "Missing delayed"):
                self.tick = f"4 0 0 0 1 {frame} 0 0"
                self.measure()
        with self.assertRaisesRegex(ValueError, "CPU clocks"):
            align(self.trace.replace("1000000", "1000"), "\n".join(self.rows))

    def test_rejects_wrong_frame_attribution(self):
        self.tick = self.tick.replace("1658000", "1664000")
        with self.assertRaisesRegex(ValueError, "end outside"):
            self.measure()
        self.trace = self.trace.replace("1648500", "1664000")
        with self.assertRaisesRegex(ValueError, "update outside"):
            self.measure()

    def test_nanosecond_intervals_correct_a_truncated_frequency_before_alignment(self):
        # At this uptime a one Hz error shifts every Update by 210 microseconds.
        start = 210_000_000_000_000
        native = ["frequency 10000000"]
        rows = ["frequency 999999999"]
        for i in range(5):
            stamp = start + i * 16_000_000
            native.append(f"{100 + i} {stamp // 100 + 1000}")
            rows.append(f"{100 + i} {stamp} {stamp + 8000000} 16 3 2 11")
        trace = "\n".join(native)
        timing = "\n".join(rows)
        self.assertEqual(align(trace, timing)[2], 1_000_000_000)
        self.assertEqual([f.update_ms for f in aligned_cpu_frames(trace, timing)], [0.1] * 5)
        self.assertEqual(align(trace, timing.replace("999999999", "1000000000"))[2], 1_000_000_000)

        end = start // 100 + 2 * 160_000 + 1200
        (tick,) = measurements(trace, timing, f"3 0 0 0 0 102 0 {end}")
        self.assertEqual(tick[1].retrieved, 102)
        with self.assertRaisesRegex(ValueError, "end outside aligned frame"):
            list(measurements(trace, timing, f"3 0 0 0 0 102 0 {end - 1201}"))

        # A single differing duration prevents the correction. Never select
        # the rate just because it puts Update inside the expected frame.
        with self.assertRaisesRegex(ValueError, "CPU clocks"):
            align(trace, timing.replace(" 16 3", " 16.000000016 3", 1))
        with self.assertRaisesRegex(ValueError, "CPU clocks"):
            align(trace, timing.replace("999999999", "999999998"))

    def test_converted_update_cannot_round_up_into_the_next_frame(self):
        # Timestamps from independent clocks. The second update lands
        # fractionally before the second CPU frame despite float rounding.
        hz = 99_999_999
        stamp = 2_100_000_010_000
        boundary = stamp * hz // 10_000_000 + 1
        native = f"frequency 10000000\n100 {stamp - 150000}\n101 {stamp}\n102 {stamp + 170000}"
        frames = [f"frequency {hz}"]
        for i in range(3):
            start = boundary + (i - 1) * 1_600_000
            frames.append(f"{100 + i} {start} {start + 100000} 16 3 2 11")
        with self.assertRaisesRegex(ValueError, "update outside aligned frame 101"):
            align(native, "\n".join(frames))
        align(native.replace(str(stamp), str(stamp + 1)), "\n".join(frames))

    def test_incomplete_repeated_and_invalid_timings_are_rejected(self):
        data = "\n".join(self.rows)
        for broken in (data.rsplit("\n", 1)[0], data.replace(self.rows[4], self.rows[3]),
                       data.replace("104 1632", "104 1631"), data.replace("1662", "1630"),
                       data.replace(" 16 3", " 16 nan"), data.replace(" 2 11", " 2 0")):
            with self.subTest(data=broken), self.assertRaises(ValueError):
                align(self.trace, broken)

    def test_cannot_mix_presentation_with_ordinary_phase_sweeps(self):
        with TemporaryDirectory() as root:
            control, player = Path(root) / "control", Path(root) / "player"
            for d in (control, player):
                d.mkdir()
                (d / "local-source").write_text("a" * 64)
                for filename in ("speed-sweep", "tick-phases", "phases.tsv"):
                    (d / filename).touch()
            (player / "presentation").touch()
            for marker in (False, True):
                if marker:
                    (player / "presentation.tsv").touch()
                with self.assertRaisesRegex(ValueError, "incomplete presentation"):
                    compare_local(control, player)
