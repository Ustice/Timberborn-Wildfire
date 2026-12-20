import io
import unittest
from contextlib import redirect_stdout

from idle_fire import recovery, report


class IdleFireTests(unittest.TestCase):
    ticks = list(range(700, 970))

    def trace(self):
        yield "0\t0\tHeat\tWanderRootBehavior\tWaitExecutor"
        yield "0\t1\tClear\tWanderRootBehavior\tWaitExecutor"
        for tick in self.ticks:
            site = "Heat" if tick == 700 else "Inside"
            yield f"{tick}\t0\t{site}\tSleepNeedBehavior\tWalkInsideExecutor"
            site = "Flames" if tick == 709 else "Clear"
            yield f"{tick}\t1\t{site}\tPlantBehavior\tWalkToPositionExecutor"

    def test_exposure_in_another_job_is_visible_even_if_the_wanderer_escapes(self):
        with redirect_stdout(io.StringIO()) as out:
            report(self.trace(), self.ticks)
        self.assertIn("0 first safe 2 later exposures 0", out.getvalue())
        self.assertIn("1 first safe 0 later exposures 1", out.getvalue())
        self.assertIn("('Flames', 'PlantBehavior', 'WalkToPositionExecutor')", out.getvalue())

    def test_missing_or_duplicate_reading_is_not_a_clear_path(self):
        rows = list(self.trace())
        for broken in (rows[:-1], rows[:5] + rows[6:], rows[:6] + rows[5:]):
            with self.assertRaises(ValueError):
                report(broken, self.ticks)

    def test_loss_is_not_escape(self):
        rows = [row.replace("Inside", "Gone") for row in self.trace()]
        with redirect_stdout(io.StringIO()) as out:
            report(rows, self.ticks)
        self.assertIn("0 first safe None", out.getvalue())

    def test_births_do_not_mask_a_loss_or_move_a_job_to_another_resident(self):
        def worker(job, injury):
            return {"Worker": {"Workplace": job}, "NeedManager": {"Needs": [{"Name": "Injury", "Points": injury}]}}

        roster = {0: [("Heat", "WanderRootBehavior", "WaitExecutor")], 1: [("Inside", "-", "-")]}
        before = {"c": worker("farm", 0), "b": worker("mill", -.2)}
        after = {"a": worker("farm", 0), "b": worker("mill", -.1)}
        with redirect_stdout(io.StringIO()):
            result = recovery(roster, before, after)
        self.assertEqual(result, {"survived": 1, "missing": 1, "exposed wanderers retaining jobs": 1})
        after["b"] = worker("farm", -.25)
        with redirect_stdout(io.StringIO()):
            result = recovery(roster, before, after)
        self.assertEqual(result, {"survived": 1, "missing": 1, "worse injury": 1})
