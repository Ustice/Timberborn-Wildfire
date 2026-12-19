import unittest

from bell_cost import DutyCost, duty_cost, enable, return_cost


class BellCostTests(unittest.TestCase):
    def test_overlapping_workers_and_loaded_idle_time(self):
        rows = [(10, "a", "FetchingWater", "False", "True"),
                (11, "b", "FetchingWater", "False", "True"),
                (12, "a", "Returning", "True", "True"),
                (13, "a", "Idle", "True", "False"),
                (15, "a", "Returning", "True", "True"),
                (16, "a", "Idle", "False", "False")]
        # Three steps, then one on the return. The other worker stays through dawn.
        self.assertEqual(duty_cost(rows, 17), DutyCost(periods=3, steps=10, volunteers=2, peak_outbound=2))
        with self.assertRaisesRegex(ValueError, "duty state"):
            duty_cost(rows, 15)

    def test_fresh_crew_excludes_return_walks_and_counts_waiting_buckets_once(self):
        rows = [(1, "a", "Returning", "True", "True"),
                (1, "b", "FetchingWater", "False", "True"),
                (2, "b", "AwaitingCredit", "False", "True"),
                (3, "b", "ApproachingFire", "True", "True"),
                (4, "b", "AwaitingApplication", "True", "True"),
                (4, "c", "AwaitingCredit", "False", "True"),
                (5, "b", "Returning", "False", "True"),
                (5, "d", "FetchingWater", "False", "True")]
        self.assertEqual(duty_cost(rows, 6), DutyCost(periods=4, steps=13, volunteers=4, peak_outbound=2))
        self.assertEqual(duty_cost([], 6), DutyCost(0, 0, 0, 0))

    def test_retry_cost_ignores_waiting_and_unloaded_walks(self):
        rows = [(10, "a", "Returning", "True", "True"),
                (11, "b", "Returning", "False", "True"),
                (12, "a", "Idle", "True", "False"),
                (20, "a", "Returning", "True", "True"),
                (21, "a", "Returning", "True", "True"),
                (22, "c", "Returning", "True", "True"),
                (26, "a", "Idle", "False", "False")]
        self.assertEqual(return_cost(rows), (1, 1, 2, 1))

    def test_compare_only_the_fire_bell_policy(self):
        raw = b'{"Wildfire.FireBell":{"AllowTankWater":false},"Other":false}'
        self.assertEqual(enable(raw), b'{"Wildfire.FireBell":{"AllowTankWater":true},"Other":false}')
        for bad in (raw * 2, enable(raw)):
            with self.assertRaisesRegex(ValueError, "disabled bell"):
                enable(bad)
