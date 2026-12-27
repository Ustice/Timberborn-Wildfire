import unittest
from copy import deepcopy

from ash_team import compare_trips, gatherer_balance


class GathererBalanceTests(unittest.TestCase):
    def setUp(self):
        self.clean = {"Good": "FertileAsh", "Amount": 1}
        self.slot = {"Inventory": "flag:Wildfire.FertileAshOutput", "GoodAmount": self.clean,
                     "FixedAmount": True, "ConsumeGood": False}
        self.job = {"Phase": 4, "Workplace": "flag"}
        self.worker = {
            "BehaviorManager": {"RunningBehavior": "worker:AshHarvestBehavior",
                                "RunningExecutorId": "AshHarvestExecutor", "ReturnToBehavior": False},
            "Wildfire.AshHarvestExecutor": self.job,
            "GoodReserver": {"CapacityReservation": self.slot},
            "GoodCarrier": {"CarriedGood": {"GoodAmount": self.clean, "Type": "Uncountable"}},
        }
        self.rows = {"worker": {"Components": self.worker}}

    def test_both_grades_in_hands_and_storage_count_once(self):
        dirty = {"Good": "ContaminatedAsh", "Amount": 1}
        self.rows["hauler"] = {"Components": {"GoodCarrier": {"CarriedGood": {"GoodAmount": dirty}}}}
        output = {"Storage": {"Goods": [self.clean, dirty]}}
        self.rows["flag"] = {"Components": {"Inventory:Wildfire.FertileAshOutput": output}}
        totals, trips = gatherer_balance(self.rows)
        self.assertEqual(totals, {"FertileAsh": 2, "ContaminatedAsh": 2})
        self.assertEqual(set(trips), {"worker"})

    def test_matching_totals_cannot_hide_a_lost_executor_or_a_different_claim(self):
        for part, change in (
            ("BehaviorManager", {"RunningBehavior": "other:AshHarvestBehavior"}),
            ("BehaviorManager", {"RunningExecutorId": "WalkToAccessibleExecutor"}),
            ("BehaviorManager", {"ReturnToBehavior": True}),
            ("GoodReserver", {"StockReservation": self.slot}),
            ("GoodReserver", {"CapacityReservation": {**self.slot, "FixedAmount": False}}),
            ("GoodReserver", {"CapacityReservation": {**self.slot, "ConsumeGood": True}}),
            ("GoodCarrier", {"CarriedGood": {"GoodAmount": self.clean, "Type": "Countable"}}),
            ("Wildfire.AshHarvestExecutor", {"Phase": 6}),
        ):
            worker = deepcopy(self.worker)
            worker[part].update(change)
            with self.subTest(change=change), self.assertRaises(ValueError):
                gatherer_balance({"worker": {"Components": worker}})

    def test_a_missing_job_cannot_disguise_an_active_executor_as_a_hauler(self):
        del self.worker["Wildfire.AshHarvestExecutor"]
        with self.assertRaisesRegex(ValueError, "executor"):
            gatherer_balance(self.rows)

    def test_fertile_reservation_cannot_cover_a_different_grade(self):
        self.job["Phase"] = 3
        del self.worker["GoodCarrier"]
        self.assertEqual(gatherer_balance(self.rows)[0], {})
        self.job["AshContamination"] = 5
        with self.assertRaisesRegex(ValueError, "reservation"):
            gatherer_balance(self.rows)
        self.job.pop("AshContamination")
        self.worker["GoodCarrier"] = {"CarriedGood": {"GoodAmount": {"Good": "ContaminatedAsh", "Amount": 1}}}
        with self.assertRaisesRegex(ValueError, "cargo"):
            gatherer_balance(self.rows)


class GathererReplayTests(unittest.TestCase):
    # The last save catches B arriving after the final frame sample.
    pickup = (12, "A", "Returning", 7)
    approach = (12, "B", "Approaching", 8)
    before = (10, 14, [(11, "A", "ReadyToCollect", 7), pickup, approach, (13, "A", "Idle", 7)])
    after = [(11, "A", "ReadyToCollect", 7), approach, pickup,
             (13, "A", "Idle", 7), (14, "B", "Harvesting", 8), (15, "B", "ReadyToCollect", 8)]
    jobs = {"B": ("Harvesting", 8)}

    def test_worker_order_can_change_and_final_save_includes_the_whole_tick(self):
        self.assertEqual(compare_trips(self.before, (11, 16, self.after), self.jobs), (3, 2))

    def test_different_or_repeated_pickup_fails_even_with_the_same_final_jobs(self):
        for replacement in ([], [self.pickup] * 2, [(13, "A", "Returning", 7)],
                            [(12, "A", "Returning", 8)], [(12, "B", "Returning", 7)]):
            with self.subTest(replacement=replacement), self.assertRaisesRegex(ValueError, "Different gatherer trips"):
                compare_trips(self.before, (11, 16, self.after[:2] + replacement + self.after[3:]), self.jobs)

    def test_final_arrival_must_match_saved_worker_phase_and_cell(self):
        for jobs in ({}, {"A": ("Harvesting", 8)}, {"B": ("Approaching", 8)}, {"B": ("Harvesting", 9)}):
            with self.subTest(jobs=jobs), self.assertRaisesRegex(ValueError, "final gatherer jobs"):
                compare_trips(self.before, (11, 16, self.after), jobs)
