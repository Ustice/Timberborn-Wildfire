import unittest

import ridge
from firebreak import CLOCKS, FIELDS, RECORDED, compare


class FirebreakTest(unittest.TestCase):
    def test_separate_recorded_seed_and_require_paired_clearings_under_each_wind(self):
        rows = [dict(field=field, weather=weather, tick=tick, seed=seed,
                     columns=1 if field in ("gap", "clearBoth") else 5,
                     firstSpread=0 if field in ("gap", "clearBoth") else 12,
                     remaining=seed % 2)
                for field in FIELDS for weather, tick in CLOCKS.items() for seed in (RECORDED, 12)]
        self.assertEqual(len(compare(rows, [12])), 20)
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            compare([r for r in rows if r["seed"] != RECORDED], [12])
        with self.assertRaisesRegex(ValueError, "Repeated"):
            compare(rows + [rows[-1]], [12])
        rows[-1]["remaining"] = 1
        with self.assertRaisesRegex(ValueError, "fire metrics"):
            compare(rows, [12])

    def test_ridge_compares_matched_seeds_and_separates_smoke_from_fire(self):
        rows = [dict(width=w, height=h, keepPine=keep, wind=wind, seed=seed,
                     crossing=0, smoke=23, spent=0, still=0, firstBase=0, firstCrown=0)
                for w, h, keep in ridge.LAYOUTS for wind in ridge.WINDS for seed in ridge.SAMPLE]
        rows[0].update(crossing=24, spent=13)
        groups = ridge.compare(rows)
        self.assertEqual(groups[0, 0, 0, 0][ridge.SAMPLE[0]]["spent"], 13)
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            ridge.compare(rows[1:])
        with self.assertRaisesRegex(ValueError, "repeated"):
            ridge.compare([*rows, rows[0]])
        with self.assertRaisesRegex(ValueError, "before a crossing"):
            ridge.compare([dict(rows[0], crossing=23)])
        with self.assertRaisesRegex(ValueError, "fuel loss"):
            ridge.compare([dict(rows[0], crossing=0)])
        with self.assertRaisesRegex(ValueError, "empty strip"):
            ridge.compare([dict(rows[0], width=1, firstBase=18)])
        with self.assertRaisesRegex(ValueError, "ignition time"):
            ridge.compare([dict(rows[0], firstCrown=121)])
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            ridge.compare([r for r in rows if not r["keepPine"]])

    def test_ridge_reports_crossing_times_and_independent_crown_ignition(self):
        blocked = dict(crossing=0, firstBase=0, firstCrown=18)
        simultaneous = dict(crossing=24, firstBase=20, firstCrown=20)
        crown_first = dict(crossing=26, firstBase=19, firstCrown=17)
        self.assertEqual(ridge.spread([blocked]), (0, "-", 1))
        self.assertEqual(ridge.spread([blocked, simultaneous, crown_first]), (2, 25, 2))
