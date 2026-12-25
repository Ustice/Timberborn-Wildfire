from copy import deepcopy
from unittest import TestCase

from station_supplies import check_crossing, deliveries, FOAM, POST, STORE


def inventory(good, units):
    return {"Storage": {"Goods": [{"Good": good, "Amount": units}]}}


def claim(location, good, units):
    return {"Inventory": location, "GoodAmount": {"Good": good, "Amount": units},
            "FixedAmount": True, "ConsumeGood": False}


class StationSuppliesTests(TestCase):
    def setUp(self):
        self.post = {STORE: {"ReserveTarget": 16}, "Inventory:" + STORE: inventory("Water", 5)}
        self.depot = {"SingleGoodAllower": {"AllowedGood": FOAM}, "Inventory:Stockpile": inventory(FOAM, 4)}
        self.job = {"StockReservation": claim("depot:Stockpile", FOAM, 4),
                    "CapacityReservation": claim("post:" + STORE, FOAM, 4)}
        self.worker = {"Worker": {"Workplace": "post"}, "GoodReserver": self.job}
        self.actors = {
            "post": {"Id": "post", "Template": POST, "Components": self.post},
            "depot": {"Id": "depot", "Template": "SmallWarehouse.IronTeeth", "Components": self.depot},
            "haul": {"Id": "haul", "Template": "HaulingPost.IronTeeth", "Components": {}},
            "one": {"Id": "one", "Template": "BeaverAdult", "Components": self.worker},
        }

    def test_outbound_order_needs_both_fixed_claims_and_empty_hands(self):
        check_crossing(self.actors, "moving", solo=True)
        for slot in self.job:
            for field, value in (("ConsumeGood", True), ("FixedAmount", False)):
                with self.subTest(slot=slot, field=field), self.assertRaises(ValueError):
                    changed = deepcopy(self.actors)
                    changed["one"]["Components"]["GoodReserver"][slot][field] = value
                    deliveries(changed)
        self.worker["GoodCarrier"] = {"CarriedGood": {"GoodAmount": self.job["StockReservation"]["GoodAmount"]}}
        with self.assertRaises(ValueError):
            deliveries(self.actors)

    def test_two_workers_can_share_stock_but_cannot_both_book_the_last_four(self):
        self.actors["two"] = dict(deepcopy(self.actors["one"]), Id="two")
        with self.assertRaises(ValueError):
            deliveries(self.actors)
        for worker in ("one", "two"):
            for entry in self.actors[worker]["Components"]["GoodReserver"].values():
                entry["GoodAmount"]["Amount"] = 2
        _, trips = deliveries(self.actors)
        self.assertEqual([trip.units for trip in trips], [2, 2])

    def test_capacity_needs_a_matching_load_after_pickup(self):
        self.job.pop("StockReservation")
        with self.assertRaises(ValueError):
            deliveries(self.actors)
        goods = {"Good": FOAM, "Amount": 4}
        self.worker["GoodCarrier"] = {"CarriedGood": {"GoodAmount": goods, "Type": "Unavailable"}}
        _, (trip,) = deliveries(self.actors)
        self.assertIsNone(trip.source)
        with self.assertRaises(ValueError):
            check_crossing(self.actors, "moving", solo=True)
        goods["Amount"] = 3
        with self.assertRaises(ValueError):
            deliveries(self.actors)

    def test_identical_order_from_a_hauler_does_not_take_the_warden_off_watch(self):
        self.worker["Worker"]["Workplace"] = "haul"
        check_crossing(self.actors, "moving", solo=False)
        with self.assertRaises(ValueError):
            check_crossing(self.actors, "moving", solo=True)
