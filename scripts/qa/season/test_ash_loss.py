import unittest
from copy import deepcopy

from ash_loss import AshTrip


class AshTripTests(unittest.TestCase):
    def setUp(self):
        job = {"Phase": 4, "Cell": 15, "Target": {"X": 2.5, "Y": 1, "Z": 3.5},
               "AshContamination": 7, "Workplace": "flag", "Hours": 0}
        self.trip = AshTrip("worker", job)
        unit = {"Good": "ContaminatedAsh", "Amount": 1}
        self.slot = {"Inventory": "store:Stockpile", "GoodAmount": unit,
                     "FixedAmount": True, "ConsumeGood": False}
        self.worker = {
            "BehaviorManager": {"RunningBehavior": "worker:AshHarvestBehavior",
                                "RunningExecutorId": "AshHarvestExecutor", "ReturnToBehavior": False},
            "Wildfire.AshHarvestExecutor": deepcopy(job),
            "GoodCarrier": {"CarriedGood": {"GoodAmount": unit, "Type": "Uncountable"}},
            "GoodReserver": {"CapacityReservation": self.slot},
        }
        self.rows = {
            "worker": {"Components": self.worker},
            "store": {"Components": {"SingleGoodAllower": {"AllowedGood": "Kohlrabi"}}},
        }

    def test_filter_withdrawal_keeps_slot_until_reload(self):
        job = self.worker["Wildfire.AshHarvestExecutor"]
        del job["Workplace"]
        job["Hours"] = 0.125
        self.trip.check_warehouse(self.rows, "store", "Kohlrabi")
        with self.assertRaisesRegex(ValueError, "invalid reservation"):
            self.trip.check(self.rows, None)
        del self.worker["GoodReserver"]
        self.trip.check(self.rows, None)

    def test_matching_quantity_does_not_prove_destination_ownership(self):
        for change in ({"ConsumeGood": True}, {"FixedAmount": False}, {"Inventory": "other:Stockpile"}):
            with self.subTest(change=change), self.assertRaisesRegex(ValueError, "ash reservation"):
                self.worker["GoodReserver"]["CapacityReservation"] = {**self.slot, **change}
                self.trip.check_warehouse(self.rows, "store", "Kohlrabi")
        self.worker["GoodReserver"] = {"CapacityReservation": self.slot, "StockReservation": self.slot}
        with self.assertRaisesRegex(ValueError, "ash reservation"):
            self.trip.check_warehouse(self.rows, "store", "Kohlrabi")

    def test_matching_grade_does_not_prove_the_same_carrier_and_trip(self):
        for component, change in (
            ("BehaviorManager", {"RunningBehavior": "other:AshHarvestBehavior"}),
            ("BehaviorManager", {"RunningExecutorId": "OtherExecutor"}),
            ("BehaviorManager", {"ReturnToBehavior": True}),
            ("Wildfire.AshHarvestExecutor", {"AshContamination": 1}),
            ("Wildfire.AshHarvestExecutor", {"Phase": 1}),
            ("Wildfire.AshHarvestExecutor", {"Cell": 16}),
            ("Wildfire.AshHarvestExecutor", {"Target": {"X": 4.5, "Y": 1, "Z": 3.5}}),
        ):
            rows = deepcopy(self.rows)
            rows["worker"]["Components"][component].update(change)
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.trip.check_warehouse(rows, "store", "Kohlrabi")
        self.worker["GoodCarrier"]["CarriedGood"]["Type"] = "Countable"
        with self.assertRaisesRegex(ValueError, "cargo"):
            self.trip.check_warehouse(self.rows, "store", "Kohlrabi")
