import unittest

from bell_lift import witnessed_lifts, witnessed_line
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

    def test_second_bucket_moves_through_three_workers_on_the_same_ledge(self):
        rear = "c" * 32
        level = f"BELL_LIFT revision=18 from={rear} to={LOW} lower=29.4,24.5,3 upper=30.44,24.44,3 clear=True"
        peer = f"LINE_PEER revision=18 actor={HIGH} phase=AtPoint at=31.5,24.5,4"
        last = PASS.replace("revision=15", "revision=19")
        log = "\n".join([PASS, level, peer, last])
        self.assertEqual(witnessed_line(log, opening_tick=100), [
            Handoff(115, LOW, HIGH), Handoff(118, rear, LOW), Handoff(119, LOW, HIGH)])
        with self.assertRaisesRegex(ValueError, "adjacent uphill"):
            witnessed_lifts(log, opening_tick=100)
        for invalid in (
            log.replace(peer, ""),
            log.replace(peer, peer + "\n" + peer),
            log.replace("AtPoint", "Outbound"),
            log.replace("at=31.5", "at=31.75"),
            log.replace("29.4,24.5", "30.5,25.5"),
            log.replace("revision=19", "revision=18"),
            log.replace(last, last.replace(HIGH, rear)),
            log.replace(rear, HIGH),
        ):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                witnessed_line(invalid, opening_tick=100)
