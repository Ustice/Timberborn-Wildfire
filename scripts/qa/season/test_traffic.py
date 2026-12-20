from contextlib import redirect_stdout
import io
import unittest

from traffic import Reading, approach, read_probes, report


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

    def test_bypass_requires_the_previous_tick_same_resident_and_actual_tile(self):
        probes = read_probes(["10\t0\t2,3,4\tBend\t3", "11\t0\t2,3,4\tDirect\t1"], [10, 11], 2)
        row = Reading(*self.trace()[1].split("\t")[2:])
        self.assertEqual(approach(probes, 11, 0, row), "Bend")
        self.assertEqual(approach(probes, 11, 1, row), "NoSample")
        self.assertEqual(approach(probes, 11, 0, row._replace(tile="2,4,4")), "DifferentTile")

    def test_bypass_rejects_wrong_clock_roster_and_impossible_search(self):
        good = "10\t0\t2,3,4\tBend\t3"
        for rows in ([good, good], [good.replace("10", "12")], [good.replace("10", "9")],
                     [good.replace("Bend", "Direct")], [good.replace("Bend", "Missing")],
                     [good.replace("\t0", "\t2")], [good[:-1]+"18"]):
            with self.assertRaises(ValueError):
                read_probes(rows, [10, 11], 1)
