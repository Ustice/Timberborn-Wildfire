from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
import unittest

from ash import check_deposit, clean_carrier, clean_losses, harvest_day, wait_reasons


def dispatch(tick):
    return f"wildfire_timberborn_runtime_dispatched game_update_id={tick} tick={tick} delta_count=0\n"


class AshWatchTests(unittest.TestCase):
    def test_quit_dispatch_follows_the_saved_day(self):
        with TemporaryDirectory() as name:
            folder = Path(name)
            finish = "SEASON finished day=219\n"
            day = dispatch(11) + dispatch(12)
            self.assertEqual(harvest_day(folder, day + finish + dispatch(13), 219, 10, 12), day)
            for log in (day, day + finish.replace("219", "2190"), day + dispatch(13) + finish,
                        dispatch(11) + finish + dispatch(12), dispatch(11) + day + finish):
                with self.subTest(log=log), self.assertRaises(ValueError):
                    harvest_day(folder, log, 219, 10, 12)

    def test_only_the_watched_gatherer_can_explain_an_idle_day(self):
        observed = """wildfire_ash_harvest_wait workplace=a reason=unsafe_route
wildfire_fertilizer_wait workplace=a reason=no_clean_ash_target
wildfire_ash_harvest_wait workplace=ab reason=no_ash_capacity
wildfire_ash_harvest_wait workplace=a reason=no_contaminated_ash_target
wildfire_ash_harvest_wait workplace=b reason=no_clean_ash_target
wildfire_ash_harvest_wait workplace=a reason=unsafe_route"""
        self.assertEqual(wait_reasons(observed, "a"), {"unsafe_route", "no_contaminated_ash_target"})
        self.assertEqual(wait_reasons(observed, "ab"), {"no_ash_capacity"})
        self.assertEqual(wait_reasons(observed, "c"), set())


class FertileHarvestTests(unittest.TestCase):
    def test_a_correct_debit_cannot_hide_a_grade_change(self):
        before = SimpleNamespace(air=[2 << 9, 1 << 9])
        after = SimpleNamespace(air=[1 << 9, 1 << 9])
        self.assertEqual(clean_losses(before, after), {0: 1})
        for i in (0, 1):
            changed = SimpleNamespace(air=after.air.copy())
            changed.air[i] |= 1 << 12
            with self.subTest(cell=i), self.assertRaisesRegex(ValueError, "contaminated"):
                clean_losses(before, changed)

    def test_both_the_return_and_the_next_assignment_require_clean_ash(self):
        unit = {"Good": "FertileAsh", "Amount": 1}
        seat = {"Inventory": "flag:Wildfire.FertileAshOutput", "GoodAmount": unit,
                "FixedAmount": True, "ConsumeGood": False}
        job = {"Phase": 4, "Workplace": "flag", "Cell": 268738}
        row = {"Wildfire.AshHarvestExecutor": job,
               "BehaviorManager": {"RunningBehavior": "worker:AshHarvestBehavior",
                                   "RunningExecutorId": "AshHarvestExecutor", "ReturnToBehavior": False},
               "GoodCarrier": {"CarriedGood": {"GoodAmount": unit, "Type": "Uncountable"}},
               "GoodReserver": {"CapacityReservation": seat}}
        workers = {"worker": {"Id": "worker", "Components": row}}
        self.assertEqual(clean_carrier(workers, "flag"), ("worker", 268738))
        job["AshContamination"] = 2
        with self.assertRaisesRegex(ValueError, "reservation"):
            clean_carrier(workers, "flag")

        row.pop("GoodCarrier")
        job.update(Phase=1, Cell=67 + 128*(52 + 128*16))
        with self.assertRaisesRegex(ValueError, "reservation"):
            check_deposit("worker", row, "flag")
        job["AshContamination"] = 0
        check_deposit("worker", row, "flag")

    def test_finished_delivery_must_release_the_executor(self):
        row = {"BehaviorManager": {"RunningExecutorId": "AshHarvestExecutor"}}
        with self.assertRaisesRegex(ValueError, "executor"):
            check_deposit("worker", row, "flag")
        row["BehaviorManager"]["RunningExecutorId"] = "WalkToAccessibleExecutor"
        check_deposit("worker", row, "flag")
        row["GoodReserver"] = {"CapacityReservation": {
            "Inventory": "store:Stockpile", "GoodAmount": {"Good": "Water", "Amount": 1}}}
        check_deposit("worker", row, "flag")
        row["GoodReserver"]["CapacityReservation"]["GoodAmount"]["Good"] = "ContaminatedAsh"
        with self.assertRaisesRegex(ValueError, "reservation"):
            check_deposit("worker", row, "flag")
