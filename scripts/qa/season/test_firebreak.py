import unittest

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
