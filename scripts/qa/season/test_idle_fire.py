import io
import unittest
from contextlib import redirect_stdout

from idle_fire import Reading, recovery, report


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
        self.assertNotIn("air exposure samples", out.getvalue())
        self.assertIn("0 first route clear or inside 2 later route hazards 0", out.getvalue())
        self.assertIn("1 first route clear or inside 0 later route hazards 1", out.getvalue())
        self.assertIn("('Flames', 'PlantBehavior', 'WalkToPositionExecutor')", out.getvalue())

    def air_trace(self):
        yield "0\t0\tClear\tWanderRootBehavior\tWaitExecutor\tExposed"
        for tick in self.ticks:
            site = {702: "Inside", 703: "Heat"}.get(tick, "Clear")
            action = "WalkToPositionExecutor" if tick == 701 else "WaitExecutor"
            air = "-" if site == "Inside" else "Clear" if tick >= 703 else "Exposed"
            yield f"{tick}\t0\t{site}\tWanderRootBehavior\t{action}\t{air}"

    def test_walkable_air_exposure_counts_only_idle_wait_samples_after_load(self):
        with redirect_stdout(io.StringIO()) as out:
            cohort = report(self.air_trace(), self.ticks)
            worker = {"Worker": {"Workplace": "farm"}, "NeedManager": {"Needs": []}}
            result = recovery(cohort, {"a": worker}, {"a": worker})
        self.assertIn("first route clear or inside 0", out.getvalue())
        self.assertIn("first outdoor safe wait position 5", out.getvalue())
        self.assertIn("air exposure samples 2", out.getvalue())
        self.assertIn("walkable exposed idle wait samples 1", out.getvalue())
        self.assertEqual(result["exposed wanderers retaining jobs"], 1)

    def test_indoor_entry_does_not_prove_recovery(self):
        rows = list(self.air_trace())
        rows[4:] = [row.split("\t")[0] + "\t0\tInside\tSleepNeedBehavior\tWaitExecutor\t-" for row in rows[4:]]
        with redirect_stdout(io.StringIO()) as out:
            report(rows, self.ticks)
        self.assertIn("first outdoor safe wait position None", out.getvalue())

    def test_incomplete_or_impossible_air_readings_fail(self):
        rows = list(self.air_trace())
        for i, suffix in [(0, ""), (1, ""), (1, "\t-"), (2, "\tUnknown"), (3, "\tClear")]:
            broken = rows.copy()
            broken[i] = rows[i].rsplit("\t", 1)[0] + suffix
            with self.assertRaises(ValueError):
                report(broken, self.ticks)

    def test_missing_or_duplicate_reading_is_not_a_clear_path(self):
        rows = list(self.trace())
        for broken in (rows[:-1], rows[:5] + rows[6:], rows[:6] + rows[5:]):
            with self.assertRaises(ValueError):
                report(broken, self.ticks)

    def test_loss_is_not_escape(self):
        rows = [row.replace("Inside", "Gone") for row in self.trace()]
        with redirect_stdout(io.StringIO()) as out:
            report(rows, self.ticks)
        self.assertIn("0 first route clear or inside None", out.getvalue())

    def test_births_do_not_mask_a_loss_or_move_a_job_to_another_resident(self):
        def worker(job, injury):
            return {"Worker": {"Workplace": job}, "NeedManager": {"Needs": [{"Name": "Injury", "Points": injury}]}}

        roster = {0: [Reading("Heat", "WanderRootBehavior", "WaitExecutor")], 1: [Reading("Inside", "-", "-")]}
        before = {"c": worker("farm", 0), "b": worker("mill", -.2)}
        after = {"a": worker("farm", 0), "b": worker("mill", -.1)}
        with redirect_stdout(io.StringIO()):
            result = recovery(roster, before, after)
        self.assertEqual(result, {"survived": 1, "missing": 1, "exposed wanderers retaining jobs": 1})
        after["b"] = worker("farm", -.25)
        with redirect_stdout(io.StringIO()):
            result = recovery(roster, before, after)
        self.assertEqual(result, {"survived": 1, "missing": 1, "worse injury": 1})
