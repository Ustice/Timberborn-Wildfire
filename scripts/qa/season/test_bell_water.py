import unittest

from bell_water import audit_water

TANK = "1" * 32
WORKER = "2" * 32
START = f"tank {TANK} Open 16 16 -"
DEBIT = f"tank {TANK} None 15 15 -"
FILL = f"bucket {WORKER} None 1 1 {TANK}"
SHORE = f"bucket {WORKER} Produced 1 1 -"
THROW = f"bucket {WORKER} Consumed 0 0 -"


def follow(*events, allow=True, end=15):
    return audit_water([START, *events], {TANK: 16}, {TANK: end}, allow_tank=allow)


class BellWaterTests(unittest.TestCase):
    def test_large_tank_keeps_half_unreserved_after_a_real_bucket_debit(self):
        def pickup(free):
            rows = [f"tank {TANK} Open 620 {free+1} -", f"tank {TANK} None 619 {free} -", FILL, THROW]
            return audit_water(rows, {TANK: 620}, {TANK: 619}, allow_tank=True, capacities={TANK: 1200})

        self.assertEqual(pickup(600).tank_throws, 1)
        with self.assertRaisesRegex(ValueError, "protected"):
            pickup(599)

    def test_district_water_changes_are_distinct_from_bucket_costs(self):
        result = follow(DEBIT, SHORE, THROW, allow=False)
        self.assertEqual(result.pickups, [(WORKER, "-")])
        self.assertEqual(result.throws, {WORKER: 1})
        self.assertFalse(result.carried)

    def test_a_loaded_return_can_wait_for_a_depot(self):
        self.assertEqual(follow(DEBIT, FILL).carried, {WORKER: TANK})
        result = follow(DEBIT, FILL, f"bucket {WORKER} None 0 0 -", f"tank {TANK} None 16 16 -", end=16)
        self.assertFalse(result.carried or result.throws)
        self.assertEqual(result.deposits, {WORKER: 1})

    def test_no_phantom_or_unpaid_water(self):
        for events in [(THROW,), (FILL,), (DEBIT, FILL, FILL), (DEBIT, SHORE, THROW, FILL),
                       (DEBIT, FILL, THROW, THROW), (DEBIT, FILL.replace(TANK, "3" * 32)),
                       (f"tank {TANK} None 15 14 -", FILL), (f"tank {TANK} None 14 14 -", FILL)]:
            with self.subTest(events=events), self.assertRaises(ValueError):
                follow(*events)
        with self.assertRaisesRegex(ValueError, "permission"):
            follow(DEBIT, FILL, allow=False)
        with self.assertRaisesRegex(ValueError, "saved stock"):
            follow(DEBIT, FILL, end=16)

    def test_two_water_sources_on_the_same_worker(self):
        deposit = f"bucket {WORKER} None 0 0 -"
        result = follow(DEBIT, FILL, THROW, SHORE, deposit)
        self.assertEqual((result.tank_throws, result.tank_returns), (1, 0))
        result = follow(SHORE, THROW, DEBIT, FILL, deposit)
        self.assertEqual((result.tank_throws, result.tank_returns), (0, 1))
