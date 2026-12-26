import unittest
from copy import deepcopy

from ash_injury import check_interruption, check_released, check_set_down, check_stranded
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

    def test_replacement_approaches_the_same_deposit_with_its_own_walk(self):
        replacement = deepcopy(self.worker)
        del replacement["GoodCarrier"]
        replacement["Wildfire.AshHarvestExecutor"].update(Phase=1, Hours=.25)
        replacement["BehaviorManager"]["RunningBehavior"] = "other:AshHarvestBehavior"
        self.trip.check_assignment("other", replacement, phase=1)

        for component, change in (
            ("Wildfire.AshHarvestExecutor", {"Cell": 16}),
            ("Wildfire.AshHarvestExecutor", {"Target": {"X": 2.5, "Y": 2, "Z": 3.5}}),
            ("Wildfire.AshHarvestExecutor", {"AshContamination": 4}),
            ("Wildfire.AshHarvestExecutor", {"Phase": 4}),
            ("BehaviorManager", {"RunningBehavior": "worker:AshHarvestBehavior"}),
            ("BehaviorManager", {"ReturnToBehavior": True}),
        ):
            other = deepcopy(replacement)
            other[component].update(change)
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.trip.check_assignment("other", other, phase=1)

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


class AshInjuryTests(unittest.TestCase):
    def setUp(self):
        self.before = {
            "NeedManager": {"Needs": []},
            "Worker": {"Workplace": "flag"},
            "Wildfire.AshHarvestExecutor": {"Phase": 1, "Workplace": "flag"},
            "GoodReserver": {"CapacityReservation": {"GoodAmount": {"Good": "ContaminatedAsh", "Amount": 1}}},
            "BehaviorManager": {"RunningExecutorId": "AshHarvestExecutor"},
        }
        self.after = deepcopy(self.before)
        del self.after["Worker"]
        self.after["NeedManager"]["Needs"].append({"Name": "Injury", "Points": -.25})

    def test_job_and_slot_survive_synchronous_loss_of_employment(self):
        check_interruption(self.before, self.after)
        for change in ({"GoodReserver": {}}, {"Worker": self.before["Worker"]},
                       {"BehaviorManager": {"RunningExecutorId": "Idle"}},
                       {"GoodCarrier": {"CarriedGood": {"Type": "Uncountable"}}}):
            with self.subTest(change=change), self.assertRaises(ValueError):
                check_interruption(self.before, {**self.after, **change})

    def test_demolition_and_reload_keep_the_injured_carrier_in_place(self):
        patient = {**self.after, "Character": {"Position": {"X": 64.5, "Y": 16, "Z": 56.35}}}
        stranded = deepcopy(patient)
        del stranded["GoodReserver"]
        check_stranded(patient, stranded)
        for change in ({"Worker": self.before["Worker"]},
                       {"NeedManager": {"Needs": [{"Name": "Injury", "Points": -.125}]}},
                       {"Character": {"Position": {"X": 64.5, "Y": 16, "Z": 56.5}}}):
            with self.subTest(change=change), self.assertRaises(ValueError):
                check_stranded(patient, {**stranded, **change})

    def test_recovered_ash_belongs_on_the_carrier_tile_including_elevation(self):
        patient = {"Character": {"Position": {"X": 64.5, "Y": 16, "Z": 56.35}}}
        tile = {"X": 64, "Y": 56, "Z": 16}
        check_set_down(patient, {"BlockObject": {"Coordinates": tile}})
        for axis in tile:
            wrong = {**tile, axis: tile[axis] + 1}
            with self.subTest(axis=axis), self.assertRaisesRegex(ValueError, "set down"):
                check_set_down(patient, {"BlockObject": {"Coordinates": wrong}})

    def test_later_drinking_claim_does_not_hide_an_unreleased_ash_slot(self):
        del self.after["Wildfire.AshHarvestExecutor"]
        self.after["BehaviorManager"] = {"RunningExecutorId": "WalkInsideExecutor",
                                         "RunningBehavior": "tank:InventoryNeedBehavior"}
        drink = {"Inventory": "tank:Stockpile", "GoodAmount": {"Good": "Water", "Amount": 1}}
        self.after["GoodReserver"]["StockReservation"] = drink
        with self.assertRaises(ValueError):
            check_released(self.after)
        del self.after["GoodReserver"]["CapacityReservation"]
        check_released(self.after)
        drink["GoodAmount"]["Good"] = "ContaminatedAsh"
        with self.assertRaises(ValueError):
            check_released(self.after)
