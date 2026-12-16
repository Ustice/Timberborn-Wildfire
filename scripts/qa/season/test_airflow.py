import unittest

from airflow import compare, METHODS, RECORDED, SCENARIOS


class AirflowTest(unittest.TestCase):
    def test_transfer_to_an_outlet_can_leave_the_network_blocked(self):
        rows = [dict(scenario=case, seed=seed, method=method, moved=0, ash=0, taintedAsh=0, wetBands=0, captured=0,
                     blocked=int(method == "Off"), clearSteps=9 if method == "Off" else 10,
                     near=int(method.startswith("Near")), far=int(method.startswith("Far")), unsafeAir=int(method == "Off"),
                     tainted=0, taintedEnds=0, networkBlocked=1, allClear=9)
                for case in SCENARIOS for seed in (RECORDED, 7) for method in METHODS]
        paired = compare(rows, [7])
        self.assertEqual(paired["clean", 7, "NearHigh"]["clearSteps"], 10)
        self.assertEqual(paired["clean", 7, "NearHigh"]["allClear"], 9)
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            compare(rows[1:], [7])
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            compare(rows + [rows[0]], [7])
        with self.assertRaisesRegex(ValueError, "outlet"):
            compare([*rows[:-1], dict(rows[-1], allClear=10, near=1)], [7])
        with self.assertRaisesRegex(ValueError, "exposure"):
            compare([*rows[:-1], dict(rows[-1], networkBlocked=0, far=1)], [7])
