import unittest

from crossover import compare, dispatches
from frame_windows import Window


def trace(ticks):
    return [Window(t, t * 3 // 5 > (t - 1) * 3 // 5, (16,), (16,)) for t in range(1, ticks + 1)]


class CrossoverTests(unittest.TestCase):
    def test_includes_expensive_retries_and_late_frames_until_the_next_step(self):
        rows = trace(25)
        # Step 1 starts at tick 2. The spike on tick 3 still belongs to it.
        rows[2] = Window(3, False, (16,), (25, 50))
        # Step 2 starts at tick 4, in the opposite arm.
        rows[3] = Window(4, True, (16,), (30,))
        costs = [2] * 15
        costs[3] = 32
        costs[12] = 99  # Outside the last complete 12-step comparison.
        result = compare(rows, costs, 0)
        outer, inner = result["outer"], result["inner"]
        self.assertEqual((result["firstStep"], result["lastStep"]), (1, 12))
        for group in (inner, outer):
            self.assertEqual((group["steps"], group["nativeTicks"]), (6, 10))
        self.assertEqual((outer["medianDispatchMs"], outer["meanDispatchMs"]), (2, 7))
        self.assertEqual((outer["periodsOver25"], outer["framesOver25"], outer["framesOver50"]), (1, 2, 1))
        self.assertEqual((inner["framesOver25"], inner["maxMs"]), (1, 30))
        self.assertEqual((outer["dispatchFramesOver25"], inner["dispatchFramesOver25"]), (0, 1))

    def test_matches_same_phase_six_steps_apart_in_both_directions(self):
        rows = trace(25)
        # Steps 1 and 7 have the same phase. Their two spikes cancel.
        # Step 8 (outer) and step 3 (inner) each have a smooth partner.
        due = [i for i, row in enumerate(rows) if row.due]
        for step in (1, 7, 8, 3):
            i = due[step - 1]
            rows[i] = Window(i + 1, True, (16,), (16, 25))
        costs = [1, 20, 40, 4, 50, 60, 10, 2, 3, 40, 5, 60, 99, 99, 99]
        # Outer minus inner = -9, -18, -37, -36, 45, 0.
        self.assertEqual(compare(rows, costs, 0)["paired"],
                         dict(pairs=6, medianOuterMinusInnerMs=-13.5, outerFaster=4, innerFaster=1,
                              outerOnlyOver25=1, innerOnlyOver25=1))

    def test_keeps_native_phase_balanced_after_warmup(self):
        result = compare(trace(359), [10] * 216)
        self.assertEqual((result["firstStep"], result["lastStep"]), (9, 212))
        for group in (result["inner"], result["outer"]):
            self.assertEqual((group["steps"], group["nativeTicks"]), (102, 170))

    def test_rejects_missing_boundary_bad_phase_and_incomplete_data(self):
        rows = trace(40)
        for windows, warmup in [(rows[:20], 0), (rows, 1), (rows[1:], 0)]:
            with self.subTest(warmup=warmup, ticks=len(windows)), self.assertRaises(ValueError):
                compare(windows, [1] * 24, warmup)

    def test_requires_consecutive_finite_dispatches_and_matching_endpoints(self):
        log = ("BASELINE local origin=896 speed=3\n"
               "wildfire_timberborn_step_profile tick=1 dispatch_ms=3.1\n"
               "wildfire_timberborn_step_profile tick=2 dispatch_ms=5.4\n"
               "BASELINE complete ticks=4 frames=50\n")
        self.assertEqual(dispatches(log, 4, 50), [3.1, 5.4])
        for old, new in [("tick=2", "tick=1"), ("5.4", "nan"), ("50", "51"), ("ticks=4", "ticks=3")]:
            with self.subTest(new=new), self.assertRaises(ValueError):
                dispatches(log.replace(old, new), 4, 50)
