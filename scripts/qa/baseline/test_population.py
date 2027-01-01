import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from population import paired_population


class PopulationTests(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.control, self.mod = (Path(folder.name) / name for name in ("control", "wildfire"))
        for side in (self.control, self.mod):
            side.mkdir()
            (side / "game.log").write_text("BASELINE population samples=289\n")
        self.rows = [f"{tick}\t{80 + (tick >= 80)}\t20\t3" for tick in range(289)]
        self.write(self.control, self.rows)
        self.write(self.mod, self.rows)

    def write(self, side, rows):
        (side / "population.tsv").write_text("\n".join(rows) + "\n")

    def test_report_includes_opening_changes_and_last_tick(self):
        rows = paired_population(self.control, self.mod)
        self.assertEqual([row["tick"] for row in rows], [0, 80, 288])
        self.assertEqual(rows[-1], dict(tick=288, adults=81, children=20, bots=3))

    def test_single_speed_checks_each_tick_and_requires_its_own_endpoint(self):
        with self.assertRaises(ValueError):
            paired_population(self.control, self.mod, end=240)
        rows = self.rows[:241]
        for side in (self.control, self.mod):
            (side / "game.log").write_text("BASELINE population samples=241\n")
            self.write(side, rows)
        with self.assertRaises(ValueError):
            paired_population(self.control, self.mod)
        report = paired_population(self.control, self.mod, end=240)
        self.assertEqual([row["tick"] for row in report], [0, 80, 240])

        rows[17] = "17\t81\t19\t3"
        self.write(self.mod, rows)
        with self.assertRaisesRegex(ValueError, "population at tick 17"):
            paired_population(self.control, self.mod, end=240)

    def test_matching_endpoints_and_total_do_not_hide_a_different_workforce(self):
        for counts in ("81\t19\t3", "80\t19\t4", "80\t20\t4"):
            rows = self.rows.copy()
            rows[17] = f"17\t{counts}"
            self.write(self.mod, rows)
            with self.assertRaisesRegex(ValueError, "population.*17"):
                paired_population(self.control, self.mod)

    def test_identical_incomplete_or_invalid_surveys_still_fail(self):
        for bad in (self.rows[:-1], self.rows + self.rows[-1:], [self.rows[1], *self.rows[1:]],
                    ["0\t-1\t20\t3", *self.rows[1:]], ["0\t80\t20", *self.rows[1:]]):
            for side in (self.control, self.mod):
                self.write(side, bad)
            with self.assertRaises(ValueError):
                paired_population(self.control, self.mod)

    def test_old_pairs_remain_readable_but_missing_or_mixed_evidence_fails(self):
        for side in (self.control, self.mod):
            (side / "population.tsv").unlink()
            with self.assertRaises(ValueError):
                paired_population(self.control, self.mod)
            (side / "game.log").write_text("BASELINE complete\n")
            if side == self.control:
                with self.assertRaises(ValueError):
                    paired_population(self.control, self.mod)
        self.assertIsNone(paired_population(self.control, self.mod))
