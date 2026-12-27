from copy import deepcopy
from unittest import TestCase

from warehouse import check_restart


class WarehouseRestartTests(TestCase):
    def setUp(self):
        self.before = {
            "Singletons": {"WildfireRuntime": {"Snapshot": "BEAVER\\t1", "FirePhaseTicks": 2000000}},
            "Entities": [{"Id": "bell", "Template": "Wildfire.FireBell.Folktails",
                          "Components": {"Wildfire.FireBell": {"AllowTankWater": False}}},
                         {"Id": "tank", "Template": "LargeTank.Folktails",
                          "Components": {"Inventory:Stockpile": {"Storage": {"Goods": [
                              {"Good": "Water", "Amount": 1200}]}}}}],
        }
        self.after = deepcopy(self.before)

    def test_native_entity_order_is_irrelevant(self):
        self.after["Entities"].reverse()
        check_restart(self.before, self.after)

    def test_lost_injury(self):
        self.after["Singletons"]["WildfireRuntime"]["Snapshot"] = ""
        with self.assertRaisesRegex(ValueError, "runtime"):
            check_restart(self.before, self.after)

    def test_lost_permission(self):
        self.after["Entities"][0]["Components"]["Wildfire.FireBell"]["AllowTankWater"] = True
        with self.assertRaisesRegex(ValueError, "components"):
            check_restart(self.before, self.after)

    def test_missing_water(self):
        self.after["Entities"][1]["Components"].clear()
        with self.assertRaisesRegex(ValueError, "Inventory:Stockpile"):
            check_restart(self.before, self.after)

    def load_hauler(self):
        goods = {"Good": "Paper", "Amount": 4}
        carrier = {"CarriedGood": {"GoodAmount": goods, "Type": "Available"}}
        claims = {"CapacityReservation": {"Inventory": "store:Stockpile", "GoodAmount": goods.copy(),
                                          "FixedAmount": True, "ConsumeGood": False}}
        self.before["Entities"].append({"Id": "hauler", "Template": "BeaverAdult",
                                        "Components": {"GoodCarrier": carrier, "GoodReserver": claims}})
        self.after = deepcopy(self.before)
        return self.after["Entities"][-1]

    def test_lost_cargo_with_intact_reservation(self):
        self.load_hauler()["Components"].pop("GoodCarrier")
        with self.assertRaisesRegex(ValueError, "GoodCarrier"):
            check_restart(self.before, self.after)

    def test_changed_destination_with_intact_cargo(self):
        claims = self.load_hauler()["Components"]["GoodReserver"]
        claims["CapacityReservation"]["Inventory"] = "other:Stockpile"
        with self.assertRaisesRegex(ValueError, "GoodReserver"):
            check_restart(self.before, self.after)

    def test_lost_stock_claim_before_pickup(self):
        parts = self.load_hauler()["Components"]
        del parts["GoodCarrier"]
        parts["GoodReserver"] = {"StockReservation": {"Inventory": "store:Stockpile",
                                                      "GoodAmount": {"Good": "Paper", "Amount": 4}}}
        self.before = deepcopy(self.after)
        del parts["GoodReserver"]
        with self.assertRaisesRegex(ValueError, "GoodReserver"):
            check_restart(self.before, self.after)

    def test_changed_hauler_even_with_identical_totals(self):
        self.load_hauler()["Id"] = "other"
        with self.assertRaisesRegex(ValueError, "GoodCarrier"):
            check_restart(self.before, self.after)

    def test_duplicate_owner_cannot_hide_behind_equal_cargo(self):
        hauler = self.load_hauler()
        self.after["Entities"].append(deepcopy(hauler))
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            check_restart(self.before, self.after)
