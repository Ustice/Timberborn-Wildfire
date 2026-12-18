import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from budget import measure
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
        for row in rows:
            self.assertEqual(row["n"], 12)
            self.assertEqual(row["over25"], 12 if row["target"] >= 8 else 0)
            self.assertEqual(row["target"], row["maxDelay"])

    def test_rejects_missed_ticks_unpaid_delays_and_wrong_clocks(self):
        for bad in ["1 0 0 1", "2 6 49 54", "2 8 49 57", "2 6 61 67"]:
            delays = self.delays.copy()
            delays[int(bad[0])-1] = bad
            with self.assertRaises(ValueError):
                measure(self.trace, "\n".join(delays))
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            measure(self.trace, "\n".join(self.delays[:-1]))

    def test_cannot_use_calibration_as_vanilla_control(self):
        with TemporaryDirectory() as name:
            folder = Path(name)
            for file in ("tick-budget", "budget.tsv"):
                (folder / file).touch()
                with self.assertRaisesRegex(ValueError, "Synthetic delays"):
                    audit(folder, "control")
                (folder / file).unlink()
