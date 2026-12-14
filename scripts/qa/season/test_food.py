"""Small checks for stock accounting without a game installation or save."""
import unittest

from food import FoodLedger


class FoodTests(unittest.TestCase):
    def setUp(self):
        self.ledger = FoodLedger()
        self.ledger.record("FOOD open farm 1,2,3 stock=0")
        self.ledger.record("FOOD open store 2,3,4 stock=5")

    def move(self, kind, amount, after, reason, time=0.5):
        site = "1,2,3" if kind == "farm" else "2,3,4"
        self.ledger.record(f"FOOD move {kind} {site} day=219 time={time} amount={amount} stock={after} type={reason}")

    def test_consumption_and_transfers_are_distinct_even_when_final_stock_is_unchanged(self):
        self.move("farm", 2, 2, "Produced")
        self.move("farm", -1, 1, "Consumed")
        self.move("farm", -1, 0, "None")
        self.assertEqual(0, self.ledger.totals["delivered"])
        self.move("store", 1, 6, "None")
        self.move("store", -1, 5, "Consumed")
        self.assertEqual(dict(produced=2, farm_meals=1, picked_up=1, delivered=1, store_meals=1),
                         self.ledger.totals)

    def test_duplicate_and_missing_events_are_detected(self):
        self.move("farm", 2, 2, "Produced")
        with self.assertRaisesRegex(ValueError, "Stock change"):
            self.move("farm", 2, 2, "Produced")
        with self.assertRaisesRegex(ValueError, "Closing stock"):
            self.ledger.record("FOOD close farm 1,2,3 stock=0")

    def test_unobserved_pickup_is_not_a_delivery(self):
        with self.assertRaisesRegex(ValueError, "without a pickup"):
            self.move("store", 1, 6, "None")

    def test_other_storage_routes_require_review(self):
        with self.assertRaisesRegex(ValueError, "Unexpected kohlrabi"):
            self.move("store", -2, 3, "None")

    def test_reordered_or_late_events_fail(self):
        self.move("farm", 2, 2, "Produced")
        with self.assertRaisesRegex(ValueError, "Out-of-order"):
            self.move("farm", -2, 0, "None", 0.2)
        self.ledger.record("FOOD close farm 1,2,3 stock=2")
        with self.assertRaisesRegex(ValueError, "late"):
            self.move("store", -1, 4, "Consumed")


if __name__ == "__main__":
    unittest.main()
