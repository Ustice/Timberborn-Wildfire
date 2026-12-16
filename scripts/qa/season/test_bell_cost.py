import unittest

from bell_cost import duty_cost, enable


class BellCostTests(unittest.TestCase):
    def test_overlapping_workers_and_loaded_idle_time(self):
        rows = [(10, "a", "FetchingWater", "False", "True"),
                (11, "b", "FetchingWater", "False", "True"),
                (12, "a", "Returning", "True", "True"),
                (13, "a", "Idle", "True", "False"),
                (15, "a", "Returning", "True", "True"),
                (16, "a", "Idle", "False", "False")]
        # Three steps, then one on the return. The other worker stays through dawn.
        self.assertEqual(duty_cost(rows, 17), (3, 10))
        with self.assertRaisesRegex(ValueError, "duty state"):
            duty_cost(rows, 15)

    def test_compare_only_the_fire_bell_policy(self):
        raw = b'{"Wildfire.FireBell":{"AllowTankWater":false},"Other":false}'
        self.assertEqual(enable(raw), b'{"Wildfire.FireBell":{"AllowTankWater":true},"Other":false}')
        for bad in (raw * 2, enable(raw)):
            with self.assertRaisesRegex(ValueError, "disabled bell"):
                enable(bad)
