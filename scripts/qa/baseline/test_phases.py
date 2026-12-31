import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from compare import compare_local
from frame_clock import FireClock
from phases import differences, measure, peak_ticks, summarize


class PhaseTests(unittest.TestCase):
    def setUp(self):
        rows = ["frequency\t1000", "0\t0\t0\t0\t1\t0"]
        self.samples = []
        for i in range(288):
            tick, begin = i + 1, i * 40
            rows.extend([f"{2*i+1} {begin+10} {i} {i} 1 0",
                         f"{2*i+2} {begin+40} {tick} {tick} 1 0"])
            self.samples.append(f"{tick} {begin+14} {begin+17} {begin+27} 15")
        self.trace = "\n".join(rows).replace(" ", "\t")

    def test_anchors_the_singleton_pass_to_its_enclosing_frame(self):
        rows = measure(self.trace, "\n".join(self.samples))
        self.assertEqual(rows[0], dict(speed=1, due=False, collections=0, before=4, regularToLate=3,
                                       lateToScheduling=10, after=13, regularToScheduling=13, total=30, buckets=15))
        self.assertEqual([sum(x["due"] for x in rows if x["speed"] == speed) for speed in range(1, 4)],
                         [57, 58, 57])

    def test_all_saved_phases_classify_ticks_across_speed_changes(self):
        original = measure(self.trace, "\n".join(self.samples))
        for phase in range(1, 5):
            clock = FireClock(91, phase)
            rows = measure(self.trace, "\n".join(self.samples), clock)
            due = [i for i, row in enumerate(rows, 1) if row["due"]]
            self.assertEqual(due, [clock.due_tick(i) for i in range(1, 174)])
            with self.assertRaisesRegex(ValueError, "Different phase schedules"):
                differences(original, rows)

    def test_frame_tail_splits_time_after_scheduling_on_the_same_tick(self):
        samples = [f"{sample} {i*2+1} {i*40+29} {i*40+34}" for i, sample in enumerate(self.samples)]
        rows = measure(self.trace, "\n".join(samples))
        for row in rows:
            parts = [row[key] for key in ("schedulingToLateUpdate", "lateUpdateToEndOfFrame", "endOfFrameToUpdate")]
            self.assertEqual(parts, [2, 5, 6])
            self.assertEqual(sum(parts), row["after"])
        self.assertEqual(summarize(differences(rows, rows))[0]["mediansMs"]["endOfFrameToUpdate"], 0)
        with self.assertRaisesRegex(ValueError, "Mixed"):
            differences(rows, measure(self.trace, "\n".join(self.samples)))

    def test_rejects_misaligned_frame_tail(self):
        for marker in ("2 29 34", "1 26 34", "1 35 34", "1 29 41", "1 29", "1 29 34 35"):
            with self.subTest(marker=marker), self.assertRaisesRegex(ValueError, "frame tail"):
                measure(self.trace, "\n".join([self.samples[0] + " " + marker, *self.samples[1:]]))

    def test_rejects_partial_frame_tail_coverage(self):
        with self.assertRaisesRegex(ValueError, "Mixed frame tail"):
            measure(self.trace, "\n".join([self.samples[0] + " 1 29 34", *self.samples[1:]]))

    def test_each_peak_keeps_both_readings_at_the_same_tick(self):
        control = measure(self.trace, "\n".join(self.samples))
        mod = [row.copy() for row in control]
        control[95].update(total=75, collections=1)
        mod[1].update(total=100, regularToScheduling=90, collections=2)
        peaks = peak_ticks(control, mod)
        self.assertEqual([row["tick"] for row in peaks], [2, 96, 97, 193])
        self.assertEqual(peaks[1]["control"]["collections"], 1)
        self.assertEqual(peaks[1]["wildfire"]["collections"], 0)
        self.assertEqual(peaks[0], dict(speed=1, tick=2, due=True,
            control=dict(totalMs=30, regularToSchedulingMs=13, collections=0),
            wildfire=dict(totalMs=100, regularToSchedulingMs=90, collections=2)))
        self.assertNotIn("collections", summarize(differences(control, mod))[0]["mediansMs"])

    def test_collection_between_ticks_is_not_charged_to_the_next_tick(self):
        rows = self.trace.splitlines()
        for i in range(2, len(rows)):
            rows[i] = rows[i].rsplit("\t", 1)[0] + "\t" + ("1" if i == 2 else "2")
        ticks = measure("\n".join(rows), "\n".join(self.samples))
        self.assertEqual(sum(row["collections"] for row in ticks), 1)
        self.assertEqual(ticks[0]["collections"], 1)

    def test_collection_report_keeps_idle_gaps_and_multiple_increments(self):
        from frame_clock import collection_gaps, intervals

        rows = self.trace.splitlines()
        # Start at seven, observe two collections before the first tick
        # and one on the last callback of the sweep.
        counts = [7] + [9] * (len(rows) - 3) + [10]
        for i, count in enumerate(counts, 1):
            rows[i] = rows[i].rsplit("\t", 1)[0] + f"\t{count}"
        gaps = intervals("\n".join(rows), end=288, local=True)
        self.assertEqual(collection_gaps(gaps), [
            dict(interval=1, fromTick=0, toTick=0, scheduledSteps=0, gapMs=10, collections=2),
            dict(interval=576, fromTick=287, toTick=288, scheduledSteps=0, gapMs=30, collections=1),
        ])

    def test_rejects_stamps_from_another_frame_or_callback_order(self):
        for wrong in ("1 2 15 31", "1 11 16 41", "1 11 16 15", "1 15 12 16", "2 11 12 13"):
            with self.subTest(wrong=wrong), self.assertRaisesRegex(ValueError, "Stamps outside|Mismatched"):
                measure(self.trace, "\n".join([wrong + " 15", *self.samples[1:]]))

    def test_rejects_a_timer_that_cannot_cover_the_recorded_callbacks(self):
        for duration in (0, 2, 35):
            with self.assertRaisesRegex(ValueError, "bucket duration"):
                measure(self.trace, "\n".join([f"1 14 17 27 {duration}", *self.samples[1:]]))

    def test_rejects_missing_and_repeated_ticks(self):
        for samples in (self.samples[:-1], self.samples + [self.samples[-1]]):
            with self.assertRaisesRegex(ValueError, "Missing|Extra"):
                measure(self.trace, "\n".join(samples))

    def test_cannot_pair_phase_recording_with_plain_sweep(self):
        with TemporaryDirectory() as root:
            control, mod = Path(root) / "control", Path(root) / "mod"
            for folder in (control, mod):
                folder.mkdir()
                (folder / "local-source").write_text("b" * 64)
                (folder / "speed-sweep").write_text("96")
            (control / "tick-phases").touch()
            (control / "phases.tsv").touch()
            with self.assertRaisesRegex(ValueError, "Mixed or incomplete"):
                compare_local(control, mod)

    def test_paired_medians_subtract_before_grouping(self):
        control = measure(self.trace, "\n".join(self.samples))
        mod = [r.copy() for r in control]
        opening = [i for i, row in enumerate(control) if row["speed"] == 1 and not row["due"]]
        for i, index in enumerate(opening):
            control[index]["total"] = i
            mod[index]["total"] = i + 3 if i < 20 else 0
        paired = summarize(differences(control, mod))
        self.assertEqual(paired[0]["mediansMs"]["total"], 3)
        self.assertEqual(paired[1]["mediansMs"]["total"], 0)
