from contextlib import redirect_stdout
import io
import unittest

from traffic import Reading, approach, read_probes, report, street_entries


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

    def test_fast_walker_changing_levels_requires_the_previous_destination_reading(self):
        with redirect_stdout(io.StringIO()):
            _, entries = report(self.trace(tile="6,3,5"), [10, 11], complete=True)
            self.assertEqual(sum(entries.values()), 1)
            _, entries = report(self.trace(tile="6,3,5", prior="Clear"), [10, 11], complete=True)
            self.assertFalse(entries)
        old = self.trace(tile="6,3,5", prior="-")
        with self.assertRaisesRegex(ValueError, "previous field"):
            report(old, [10, 11], complete=True)
        with redirect_stdout(io.StringIO()) as output:
            _, entries = report(old, [10, 11])
        self.assertFalse(entries)
        self.assertIn("no earlier reading at the destination 1", output.getvalue())

    def test_street_reconstruction_uses_the_destination_on_both_ticks(self):
        def audit(prior, first, second):
            return street_entries(self.trace(prior=prior), [10, 11], ["2,3,4", "1,3,4"],
                                  [[first, 0], [second, 0]])

        self.assertEqual(audit("-", 2, 3), dict(existing=1, new=0, recovered=1))
        self.assertEqual(audit("Heat", 2, 3), dict(existing=1, new=0, recovered=0))
        self.assertEqual(audit("-", 1, 3), dict(existing=0, new=1, recovered=0))
        for prior, first, second in (("Clear", 2, 3), ("Heat", 1, 3), ("-", 2, 0)):
            with self.assertRaisesRegex(ValueError, "disagrees"):
                audit(prior, first, second)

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
