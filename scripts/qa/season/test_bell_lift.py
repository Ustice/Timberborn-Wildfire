import unittest

from bell_lift import witnessed_lifts
from bell_water import Handoff

LOW, HIGH = "a" * 32, "b" * 32
PASS = f"BELL_LIFT revision=15 from={LOW} to={HIGH} lower=30.44,24.44,3 upper=31.5,24.5,4 clear=True"


class BellLiftTests(unittest.TestCase):
    def test_lift_steps_start_at_load_and_follow_stock_order(self):
        second = PASS.replace("15", "19").replace(LOW, "c" * 32)
        self.assertEqual(witnessed_lifts(f"noise\n{PASS}\n{second}", opening_tick=100),
                         [Handoff(115, LOW, HIGH), Handoff(119, "c" * 32, HIGH)])
        with self.assertRaisesRegex(ValueError, "Unordered"):
            witnessed_lifts(f"{second}\n{PASS}", opening_tick=100)

    def test_check_real_reach_as_well_as_tile_centers(self):
        for upper, reason in [
            ("31.5,24.5,3", "adjacent uphill"),
            ("31.5,25.5,4", "adjacent uphill"),
            ("31.75,24.5,4", "out of reach"),
            ("31.1,24.5,4", "outside the post"),
            ("31.5,nan,4", "coordinates"),
        ]:
            with self.subTest(upper=upper), self.assertRaisesRegex(ValueError, reason):
                witnessed_lifts(PASS.replace("31.5,24.5,4", upper), opening_tick=100)

    def test_missing_incomplete_or_obstructed_witness_fails_closed(self):
        for log in ("", PASS + "\nBELL_LIFT", PASS.replace("True", "False")):
            with self.subTest(log=log), self.assertRaises(ValueError):
                witnessed_lifts(log, opening_tick=100)
