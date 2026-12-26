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
            "BehaviorManager": {"RunningBehavior": "hauler:CarryRootBehavior",
                                "RunningExecutorId": "WalkToAccessibleExecutor"},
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
