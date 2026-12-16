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
        with self.assertRaisesRegex(ValueError, "inventory"):
            check_restart(self.before, self.after)
