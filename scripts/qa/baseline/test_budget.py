import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from budget import add_frame_timing, measure, paired_results, paired_spread, plan
from frame_windows import Window
from compare import audit


class BudgetTests(unittest.TestCase):
    def setUp(self):
        times = ["frequency\t1000", "0 0 0 0 1 0"]
        self.delays = []
        stamp = tick = 0
        for block in range(18):
            order = [(value + 2 * block) % 16 for value in (0, 6, 12, 2, 8, 14, 4, 10)]
            for duration in order + order[::-1]:
                tick += 1
                stamp += 16
                times.append(f"{2*tick-1} {stamp} {tick-1} {tick-1} 1 0")
                self.delays.append(f"{tick} {duration} {stamp+1} {stamp+1+duration}")
                stamp += 25 if duration >= 8 else 16
                times.append(f"{2*tick} {stamp} {tick} {tick} 1 0")
        self.trace = "\n".join(times)

    def test_counts_only_the_frame_containing_each_delay(self):
        rows = measure(self.trace, "\n".join(self.delays))
        self.assertEqual(len(rows), 24)
        self.assertEqual(sum(row["n"] for row in rows), 285)
        for row in rows:
            self.assertIn(row["n"], (11, 12))
            self.assertEqual(row["over25"], row["n"] if row["target"] >= 8 else 0)
            self.assertEqual(row["target"], row["maxDelay"])

    def test_groups_unity_peaks_by_speed_and_total_delay_even_after_the_tick(self):
        rows = measure(self.trace, "\n".join(self.delays))
        frames = [Window(tick, False, (16,), (16, 33 if tick in (2, 96) else 16))
                  for tick in range(1, 288)]
        add_frame_timing(rows, frames, True)
        affected = [(r["speed"], r["target"]) for r in rows if r["unity"]["over25"]]
        self.assertEqual(affected, [(1, 6)])
        with self.assertRaisesRegex(ValueError, "Missing Unity"):
            add_frame_timing(rows, frames[:-1], False)

    def test_rejects_missed_ticks_unpaid_delays_and_wrong_clocks(self):
        for bad in ["1 0 0 1", "2 6 49 54", "2 8 49 57", "2 6 61 67"]:
            delays = self.delays.copy()
            delays[int(bad[0])-1] = bad
            with self.assertRaises(ValueError):
                measure(self.trace, "\n".join(delays))
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            measure(self.trace, "\n".join(self.delays[:-1]))

    def test_spreading_cannot_hide_a_stall_between_ticks(self):
        times = ["frequency\t1000", "0 0 0 0 1 0"]
        stamp = 0
        delays = []
        for tick in range(1, 289):
            for part, duration in enumerate(plan(tick, True)):
                delays.append(f"{tick} {duration} {stamp+1} {stamp+1+duration}")
                stamp += 31 if tick == 2 and part == 1 else 16
                times.append(f"{len(delays)} {stamp} {tick} {tick} 1 0")
        trace = "\n".join(times)
        rows = measure(trace, "\n".join(delays), spread=True)
        self.assertEqual(sum(row["over25"] for row in rows), 0)
        self.assertEqual(sum(row["anyOver25"] for row in rows), 1)
        self.assertEqual(plan(2, True), [2, 2, 2])
        self.assertEqual(plan(96, True), plan(96, False))
        delays[2] = delays[1]
        with self.assertRaisesRegex(ValueError, "outside tick"):
            measure(trace, "\n".join(delays), spread=True)

    def test_cannot_use_calibration_as_vanilla_control(self):
        with TemporaryDirectory() as name:
            folder = Path(name)
            for file in ("tick-budget", "budget.tsv"):
                (folder / file).touch()
                with self.assertRaisesRegex(ValueError, "Synthetic delays"):
                    audit(folder, "control")
                (folder / file).unlink()

    def test_mirrors_trade_the_same_delay_and_reverse_order_within_each_speed(self):
        for first in range(1, 289, 96):
            counts = {}
            for start in range(first, first + 96, 16):
                for i in range(8):
                    a, b = start + i, start + 15 - i
                    self.assertNotEqual(paired_spread(a), paired_spread(b))
                    ms = sum(plan(a, paired_spread(a)))
                    self.assertEqual(ms, sum(plan(b, paired_spread(b))))
                    counts.setdefault(ms, []).append(paired_spread(a))
            self.assertEqual(sorted(counts), list(range(0, 16, 2)))
            self.assertTrue(all(len(group) == 6 and sum(group) == 3 for group in counts.values()))

    def test_pair_whole_windows_with_their_mirror_only_under_matching_conditions(self):
        # Opposite ends of each 16-tick block get the same dose. Neutral
        # controls still report differences when both costs are zero.
        frames = [Window(t, False, (16,), (16, 33 if t in (1, 2, 3, 15, 81) else 16)) for t in range(1, 288)]
        roster = [(23, 5, 0)] * 289
        working = dict.fromkeys(range(289), 1)
        collected = set()

        def rows():
            return paired_results(frames, roster, working, collected)

        results = rows()
        self.assertEqual(sum(r["pairs"] for r in results), 141)
        first = {r["target"]: r for r in results if r["speed"] == 1}
        self.assertFalse(paired_spread(1))
        self.assertEqual(first[0]["singleOnly"], 1)
        self.assertEqual(first[6]["both"], 1)
        self.assertEqual(first[12]["spreadOnly"], 1)
        self.assertEqual(sum(r["singleOnly"] for r in results), 1)
        roster[2] = (24, 5, 0)
        working[16] = 0
        self.assertEqual(sum(r["pairs"] for r in rows()), 139)
        self.assertEqual(sum(r["excluded"] for r in rows()), 2)
        collected.update((3, 14))  # Both ends of one pair
        self.assertEqual(sum(r["pairs"] for r in rows()), 138)
        self.assertEqual(sum(r["spreadOnly"] for r in rows()), 0)
        frames[0] = frames[1]
        with self.assertRaisesRegex(ValueError, "alignment"):
            rows()
