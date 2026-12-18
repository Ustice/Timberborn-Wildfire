import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from budget import add_frame_timing, measure, plan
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
