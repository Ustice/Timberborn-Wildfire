import unittest
from types import SimpleNamespace

from ash_balance import stock, total_ash


class AshBalanceTest(unittest.TestCase):
    def test_count_goods_once_while_a_delivery_has_a_reserved_destination(self):
        fertile = {"Good": "FertileAsh", "Amount": 1}
        tainted = {"Good": "ContaminatedAsh", "Amount": 2}
        worker = {"GoodReserver": {"CapacityReservation": {"GoodAmount": fertile}},
                  "Inventory:Wildfire.FertilizerSatchel": {"Storage": {"Goods": [fertile]}}}
        rows = {
            "farmer": {"Template": "BeaverAdult", "Components": worker},
            "hauler": {"Template": "BeaverAdult", "Components": {
                "GoodCarrier": {"CarriedGood": {"GoodAmount": tainted}},
            }},
            "flag": {"Template": "GathererFlag.IronTeeth", "Components": {
                "Inventory:SimpleOutput": {"Storage": {"Goods": [{"Good": "Berries", "Amount": 20}]}},
            }},
        }

        ground = SimpleNamespace(air=[1 << 9, (2 << 9) | (5 << 12)])
        self.assertEqual(total_ash(ground, stock(rows)), 6)
        worker.pop("Inventory:Wildfire.FertilizerSatchel")
        self.assertEqual(total_ash(ground, stock(rows)), 5)
