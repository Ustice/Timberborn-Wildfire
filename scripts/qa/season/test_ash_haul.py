import unittest
from copy import deepcopy

from ash_haul import check_pickup, check_return


class RecoveredAshTests(unittest.TestCase):
    def setUp(self):
        unit = {"Good": "ContaminatedAsh", "Amount": 1}
        output = {"Inventory": "center:SimpleOutputInventory", "GoodAmount": unit,
                  "FixedAmount": True, "ConsumeGood": False}
        self.actor = {
            "Worker": {"Workplace": "center"},
            "Character": {"Position": {"X": 64.5, "Y": 16, "Z": 65.1}},
            "BehaviorManager": {"RunningBehavior": "hauler:CarryRootBehavior", "ReturnToBehavior": True,
                                "RunningExecutorId": "WalkToAccessibleExecutor", "RunningExecutorElapsedTime": 5.4},
            "GoodReserver": {"CapacityReservation": output},
            "GoodCarrier": {"CarriedGood": {"GoodAmount": unit, "Type": "Available"}},
        }
        self.loaded = {
            "hauler": {"Template": "BeaverAdult", "Components": self.actor},
            "center": {"Template": "DistrictCenter.IronTeeth", "Components": {}},
        }
        inventory = {"Storage": {"Goods": [unit]}}
        self.waiting = deepcopy(self.loaded)
        self.waiting["pile"] = {"Template": "RecoveredGoodStack", "Components": {"Inventory:GoodStack": inventory}}
        outbound = self.waiting["hauler"]["Components"]
        del outbound["GoodCarrier"]
        outbound["GoodReserver"]["StockReservation"] = {**output, "Inventory": "pile:GoodStack", "FixedAmount": False}
        self.delivered = deepcopy(self.loaded)
        self.delivered["hauler"]["Components"] = {}
        self.delivered["center"]["Components"]["Inventory:SimpleOutputInventory"] = inventory

    def test_pickup_releases_only_the_matching_pile(self):
        check_pickup(self.waiting, self.loaded)
        with self.assertRaisesRegex(ValueError, "survived"):
            check_pickup(self.waiting, {**self.loaded, "pile": self.waiting["pile"]})
        source = self.waiting["hauler"]["Components"]["GoodReserver"]["StockReservation"]
        source["Inventory"] = "other:GoodStack"
        with self.assertRaisesRegex(ValueError, "reservation"):
            check_pickup(self.waiting, self.loaded)

    def test_delivery_requires_the_booked_output_and_no_second_unit(self):
        saved = deepcopy(self.loaded)
        check_return(saved, self.loaded, self.delivered)
        self.delivered["hauler"]["Components"]["GoodCarrier"] = self.actor["GoodCarrier"]
        with self.assertRaisesRegex(ValueError, "one unit"):
            check_return(saved, self.loaded, self.delivered)
        self.actor["GoodReserver"]["CapacityReservation"]["FixedAmount"] = False
        with self.assertRaisesRegex(ValueError, "reservation"):
            check_return(saved, self.loaded, self.delivered)

    def test_unemployed_hauler_keeps_the_original_slot_and_native_return(self):
        del self.actor["Worker"]
        saved = deepcopy(self.loaded)
        check_return(saved, self.loaded, self.delivered, off_duty=True)
        with self.assertRaisesRegex(ValueError, "employment"):
            check_return(saved, self.loaded, self.delivered)
        self.actor["BehaviorManager"]["ReturnToBehavior"] = False
        with self.assertRaisesRegex(ValueError, "native carry"):
            check_return(saved, self.loaded, self.delivered, off_duty=True)

    def test_a_restored_slot_does_not_prove_continuity_of_the_walk(self):
        saved = deepcopy(self.loaded)
        self.actor["BehaviorManager"]["RunningExecutorElapsedTime"] = 0
        with self.assertRaisesRegex(ValueError, "restarted"):
            check_return(saved, self.loaded, self.delivered)

    def test_reload_cannot_redirect_a_former_worker_to_a_different_center(self):
        del self.actor["Worker"]
        saved = deepcopy(self.loaded)
        self.loaded["second"] = deepcopy(self.loaded["center"])
        self.actor["GoodReserver"]["CapacityReservation"]["Inventory"] = "second:SimpleOutputInventory"
        with self.assertRaisesRegex(ValueError, "district job"):
            check_return(saved, self.loaded, self.delivered, off_duty=True)
