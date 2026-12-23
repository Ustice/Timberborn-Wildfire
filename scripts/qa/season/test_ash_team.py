import unittest

from ash_team import compare_trips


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
