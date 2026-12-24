import unittest

from ash_team import compare_trips, gatherer_balance


class GathererBalanceTests(unittest.TestCase):
    def test_both_grades_in_hands_and_storage_count_once(self):
        clean = {"Good": "FertileAsh", "Amount": 1}
        dirty = {"Good": "ContaminatedAsh", "Amount": 1}
        slot = {"Inventory": "flag:Wildfire.FertileAshOutput", "GoodAmount": clean}
        worker = {"Wildfire.AshHarvestExecutor": {"Phase": 4, "Workplace": "flag"},
                  "GoodReserver": {"CapacityReservation": slot},
                  "GoodCarrier": {"CarriedGood": {"GoodAmount": clean}}}
        rows = {"worker": {"Components": worker},
                "hauler": {"Components": {"GoodCarrier": {"CarriedGood": {"GoodAmount": dirty}}}},
                "flag": {"Components": {"Inventory:Wildfire.FertileAshOutput": {"Storage": {"Goods": [clean, dirty]}}}}}
        totals, trips = gatherer_balance(rows)
        self.assertEqual(totals, {"FertileAsh": 2, "ContaminatedAsh": 2})
        self.assertEqual(set(trips), {"worker"})

    def test_fertile_reservation_cannot_cover_a_different_grade(self):
        seat = {"Inventory": "flag:Wildfire.FertileAshOutput", "GoodAmount": {"Good": "FertileAsh", "Amount": 1}}
        job = {"Phase": 3, "Workplace": "flag"}
        worker = {"Wildfire.AshHarvestExecutor": job, "GoodReserver": {"CapacityReservation": seat}}
        rows = {"worker": {"Components": worker}}
        self.assertEqual(gatherer_balance(rows)[0], {})
        job["AshContamination"] = 5
        with self.assertRaisesRegex(ValueError, "reservation"):
            gatherer_balance(rows)
        job.pop("AshContamination")
        worker["GoodCarrier"] = {"CarriedGood": {"GoodAmount": {"Good": "ContaminatedAsh", "Amount": 1}}}
        with self.assertRaisesRegex(ValueError, "Cargo"):
            gatherer_balance(rows)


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
