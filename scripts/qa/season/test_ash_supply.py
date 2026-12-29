"""Validate the two different native jobs that move ash to the Herbalist."""
import unittest

from ash_trip import after_deposit, flag_trip
from soap import check_supply_walk


class ContaminatedHarvestTests(unittest.TestCase):
    def setUp(self):
        self.unit = {"Good": "ContaminatedAsh", "Amount": 1}
        self.slot = {"Inventory": "flag:Wildfire.FertileAshOutput", "GoodAmount": self.unit,
                     "FixedAmount": True, "ConsumeGood": False}
        self.job = {"Phase": 2, "Workplace": "flag", "AshContamination": 5}
        self.person = {
            "BehaviorManager": {"RunningBehavior": "gatherer:AshHarvestBehavior", "ReturnToBehavior": False,
                                "RunningExecutorId": "AshHarvestExecutor"},
            "Wildfire.AshHarvestExecutor": self.job,
            "GoodReserver": {"CapacityReservation": self.slot},
        }

    def test_harvesting_requires_the_slot_before_any_ash_exists_in_hands(self):
        self.assertEqual(flag_trip("gatherer", self.person, "ContaminatedAsh"), self.job)
        self.slot["FixedAmount"] = False
        with self.assertRaisesRegex(ValueError, "reservation"):
            flag_trip("gatherer", self.person, "ContaminatedAsh")

    def test_return_needs_the_same_gatherer_and_uncredited_ash(self):
        self.job.update(Phase=4, AshContamination=7)
        cargo = {"GoodAmount": self.unit, "Type": "Uncountable"}
        self.person["GoodCarrier"] = {"CarriedGood": cargo}
        self.assertEqual(flag_trip("gatherer", self.person, "ContaminatedAsh"), self.job)
        with self.assertRaisesRegex(ValueError, "control"):
            flag_trip("other", self.person, "ContaminatedAsh")
        cargo["Type"] = "Available"
        with self.assertRaisesRegex(ValueError, "cargo"):
            flag_trip("gatherer", self.person, "ContaminatedAsh")

    def test_only_a_fresh_approach_can_keep_the_slot_after_unloading(self):
        self.job["Phase"] = 1
        self.assertEqual(after_deposit("gatherer", self.person, "flag", "ContaminatedAsh"), self.job)
        del self.person["Wildfire.AshHarvestExecutor"], self.person["BehaviorManager"]
        with self.assertRaisesRegex(ValueError, "reservation"):
            after_deposit("gatherer", self.person, "flag", "ContaminatedAsh")


class HerbalistDeliveryTests(unittest.TestCase):
    def test_four_in_transit_require_one_exact_capacity_claim_and_a_live_carry_walk(self):
        goods = {"Good": "ContaminatedAsh", "Amount": 4}
        slot = {"Inventory": "shop:Manufactory", "GoodAmount": goods, "FixedAmount": True, "ConsumeGood": False}
        courier = {
            "BehaviorManager": {"RunningBehavior": "carrier:CarryRootBehavior", "ReturnToBehavior": True,
                                "RunningExecutorId": "WalkToAccessibleExecutor"},
            "GoodCarrier": {"CarriedGood": {"GoodAmount": goods, "Type": "Unavailable"}},
            "GoodReserver": {"CapacityReservation": slot},
        }
        check_supply_walk("carrier", courier, "shop", 4)
        with self.assertRaisesRegex(ValueError, "reservation"):
            check_supply_walk("carrier", courier, "elsewhere", 4)
        courier["BehaviorManager"]["RunningExecutorId"] = "WaitExecutor"
        with self.assertRaisesRegex(ValueError, "carry walk"):
            check_supply_walk("carrier", courier, "shop", 4)
