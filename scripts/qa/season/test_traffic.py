from contextlib import redirect_stdout
import io
import unittest

from traffic import report


class TrafficTests(unittest.TestCase):
    def trace(self, tile="2,3,4", start="Clear", prior="Heat"):
        return [f"10\t0\t1,3,4\t{start}\t-\tClear\tWork\tWalk",
                f"11\t0\t{tile}\tFlames\t{prior}\tClear\tWork\tWalk"]

    def test_changed_hazard_at_destination(self):
        with redirect_stdout(io.StringIO()):
            readings, entries = report(self.trace(), [10, 11])
        self.assertEqual(readings, {"Flames": 1})
        self.assertEqual(entries, {("Heat", "Flames", "Clear", "Work", "Walk"): 1})

    def test_no_inferred_entry(self):
        for rows in (self.trace(tile="1,3,4", prior="Clear"), self.trace(start="Absent"), self.trace(start="Smoke"),
                     self.trace(prior="-"), self.trace(prior="Clear")):
            with redirect_stdout(io.StringIO()):
                readings, entries = report(rows, [10, 11])
            self.assertEqual(readings["Flames"], 1)
            self.assertFalse(entries)

    def test_missing_duplicate_and_reordered_rows(self):
        rows = self.trace()
        for bad in (rows[:1], rows * 2, rows[::-1]):
            with self.assertRaises(ValueError):
                report(bad, [10, 11])
