import unittest

from cleanup import reconcile


class AshBalanceTests(unittest.TestCase):
    def test_flood_claims_the_last_tainted_unit_and_a_clean_deposit(self):
        receipts = """wildfire_ash_pickup cell=11 units=1 band=7
wildfire_ash_washout cell=11 units=1 band=7 volume=0.0199999977
wildfire_ash_washout cell=13 units=1 band=0 volume=0"""
        self.assertEqual(reconcile({11: (2, 7), 13: (1, 0)}, {}, True, receipts),
                         (1, 1, 1, .0199999977))

    def test_equal_totals_cannot_hide_swapped_goods_or_missing_runoff(self):
        opening = {11: (1, 7), 13: (1, 0)}
        for receipts in (
            "wildfire_ash_pickup cell=11 units=1 band=7",
            "wildfire_ash_pickup cell=13 units=1 band=0\nwildfire_ash_washout cell=11 units=1 band=7 volume=.02",
            "wildfire_ash_pickup cell=11 units=1 band=6\nwildfire_ash_washout cell=13 units=1 band=0 volume=0",
            "wildfire_ash_pickup cell=11 units=1 band=7\nwildfire_ash_washout cell=13 units=1 band=0 volume=.02",
        ):
            with self.subTest(receipts=receipts), self.assertRaises(ValueError):
                reconcile(opening, {}, True, receipts)
