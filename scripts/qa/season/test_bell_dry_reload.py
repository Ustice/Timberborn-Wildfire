import unittest

from bell_dry_reload import check_work
from bell_water import audit_water, check_buckets

ACTOR = "a" * 32
SHOP = "b" * 32
OTHER = "c" * 32
OPEN = f"bucket {ACTOR} Open 1 1 -"
EMPTY = f"bucket {ACTOR} None 0 0 -"
PICKUP = f"bucket {ACTOR} Produced 1 1 -"
DELIVERY = ("10", ACTOR, "ApproachingFire", "True", "True", "True", "-")
RETREAT = ("20", ACTOR, "Returning", "True", "True", "True", "-")
RELEASE = ("26", ACTOR, "Idle", "False", "False", "False", "-")
ROWS = [DELIVERY, RETREAT, RELEASE]


class DryReloadTests(unittest.TestCase):
    def test_no_new_water_on_reload(self):
        flow = audit_water([OPEN, EMPTY], {}, {}, allow_tank=False, saved_shore={ACTOR})
        self.assertEqual(flow.opening, {ACTOR})
        self.assertFalse(flow.pickups or flow.throws or flow.carried)
        self.assertEqual(flow.deposits, {ACTOR: 1})
        check_buckets(flow, ROWS, [])
        check_work(ROWS, {ACTOR: SHOP}, [("53", ACTOR, SHOP)])

    def test_only_expected_unreserved_opening_buckets_count(self):
        for lines in ([], [PICKUP], [OPEN, OPEN], [OPEN.replace(ACTOR, OTHER)], [OPEN.replace("1 1", "1 0")]):
            with self.subTest(lines=lines), self.assertRaises(ValueError):
                audit_water(lines, {}, {}, allow_tank=False, saved_shore={ACTOR})
        with self.assertRaises(ValueError):
            audit_water([OPEN], {}, {}, allow_tank=False)

    def test_original_carrier_must_be_clear_of_duty_and_at_the_same_job(self):
        for records in ([], [("20", ACTOR, SHOP)], [("53", OTHER, SHOP)], [("53", ACTOR, OTHER)]):
            with self.subTest(records=records), self.assertRaises(ValueError):
                check_work(ROWS, {ACTOR: SHOP}, records)
        with self.assertRaises(ValueError):
            check_work([DELIVERY, RELEASE], {ACTOR: SHOP}, [("53", ACTOR, SHOP)])
