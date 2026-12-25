import unittest

from sowing import (BEDS, CONTROL, JOB, MARKED, SATCHEL, UNIT, carrier, changes,
                    check_plans, check_soil, dose_windows)


class SowingSaveTest(unittest.TestCase):
    def test_fertilizer_orders_do_not_replace_the_native_planting_area(self):
        beds = [dict(X=i % 128, Y=i // 128 % 128, Z=16) for i in sorted(BEDS)]
        orders = dict(Maintained="270789,270917,271429", CropDesignations="", ForestryDesignations="")
        state = dict(PlantingService=dict(PlantingMap=dict(Kohlrabi=beds)), WildfireFertilizeDesignations=orders)
        check_plans(state, MARKED)
        for change in (dict(Maintained=orders["Maintained"] + ",270789"), dict(CropDesignations="270789")):
            with self.subTest(change=change), self.assertRaisesRegex(ValueError, "marks"):
                check_plans(dict(state, WildfireFertilizeDesignations=orders | change), MARKED)
        beds[-1]["Z"] += 1
        with self.assertRaisesRegex(ValueError, "seedbed"):
            check_plans(state, MARKED)

    def test_a_dose_can_settle_between_frames_but_must_stay_bound_in_the_save(self):
        history = {cell: [(0, False, 0), (10, True, 1)] for cell in MARKED}
        history[CONTROL] = [(0, False, 0), (7, True, 0)]
        windows = dose_windows(100, history)
        rows = [f"ASH\t{cell}\t1\t1\t7\t109\t160\t2\t221\t221" for cell in sorted(MARKED)]
        snapshot = "\n".join(rows)
        check_soil(snapshot, 160, windows)
        check_soil("", 100, {})
        faults = {
            "missing dose": "\n".join(rows[1:]),
            "duplicate": snapshot + "\n" + rows[0],
            "treated control": snapshot + "\n" + rows[0].replace("270789", str(CONTROL)),
            "loose ash": snapshot.replace("\t7\t", "\t0\t"),
            "empty on that step": snapshot.replace("109", "107"),
            "after observation": snapshot.replace("109", "111"),
            "stale reading": snapshot.replace("160", "159"),
            "aged too soon": snapshot.replace("221", "220"),
        }
        for fault, changed in faults.items():
            with self.subTest(fault=fault), self.assertRaises(ValueError):
                check_soil(changed, 160, windows)


class SowingHistoryTest(unittest.TestCase):
    def test_paused_repaint_requires_cancellation_even_when_the_mark_is_back(self):
        job = {"Phase": 2, "OrderCell": 271429}
        worker = {
            JOB: job,
            SATCHEL: {"Storage": {"Goods": [UNIT]}},
            "BehaviorManager": {"RunningBehavior": "farmer:FertilizerBehavior",
                                "RunningExecutorId": "FertilizerExecutor", "ReturnToBehavior": True},
        }
        rows = {"farmer": {"Components": worker}}
        carrier(rows)
        with self.assertRaises(ValueError):
            carrier(rows, cancelled=True)
        job["OrderCell"] = -1
        carrier(rows, cancelled=True)
        with self.assertRaises(ValueError):
            carrier(rows)
        worker["BehaviorManager"]["RunningBehavior"] = "other:FertilizerBehavior"
        with self.assertRaisesRegex(ValueError, "planting job"):
            carrier(rows, cancelled=True)

    def test_same_final_field_can_hide_a_lost_job(self):
        control, target, other, visit = 270788, 270789, 270917, 271429
        paired = [(False, 1), (True, 1)]
        late = [(True, 0), (True, 1)]

        def trace(first=paired, last=late, ordinary=((True, 0),)):
            paths = {control: ordinary, target: first, other: paired, visit: last}
            return "\n".join(f"SOW t={t} cell={cell} planted={plant} dose={dose}"
                             for cell, path in paths.items()
                             for t, (plant, dose) in enumerate([(False, 0), *path]))

        changes(trace(), target)
        for invalid in (trace(first=late), trace(last=paired), trace(last=late[:1]),
                        trace(first=[(False, 1), (False, 0), *paired]), trace(ordinary=late)):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                changes(invalid, target)

    def test_same_sample_planting_needs_the_saved_dose_and_two_distinct_pickups(self):
        opening = [f"SOW t=0 cell={cell} planted=False dose=0" for cell in (270788, 270789, 270917, 271429)]
        moves = [
            "DOSE worker=2 held=1 cell=271429 seedbed=True planted=False",
            "SOW t=9 cell=270788 planted=True dose=0",
            "DOSE worker=0 held=0 cell=270789 seedbed=False planted=True",
            "SOW t=10 cell=270789 planted=True dose=1",
            "SOW t=10 cell=270917 planted=True dose=0",
            "DOSE worker=2 held=0 cell=271429 seedbed=True planted=False",
            "SOW t=11 cell=271429 planted=False dose=1",
            "DOSE worker=0 held=1 cell=270917 seedbed=False planted=True",
            "SOW t=15 cell=271429 planted=True dose=1",
            "DOSE worker=0 held=0 cell=270917 seedbed=False planted=True",
            "SOW t=19 cell=270917 planted=True dose=1",
        ]
        log = "\n".join(opening + moves)
        changes(log, -1)
        # The later visit can be assigned to a different worker on another run.
        changes(log.replace("worker=0 held=1 cell=270917", "worker=3 held=1 cell=270917")
                .replace("worker=0 held=0 cell=270917", "worker=3 held=0 cell=270917"), -1)
        with self.assertRaises(ValueError):
            changes(log, 271429, repaint=True)

        for broken in (
            *(log.replace(line, "") for line in moves if line.startswith("DOSE ")),
            log.replace("worker=2 held=0", "worker=1 held=0"),
            log.replace("worker=2", "worker=0"),
            log.replace("seedbed=True", "seedbed=False"),
            log.replace("held=0 cell=270789", "held=0 cell=271429"),
            log.replace(moves[2] + "\n" + moves[3], moves[3] + "\n" + moves[2]),
            log + "\n" + moves[-2],
            log + "\nDOSE failed",
        ):
            with self.subTest(broken=broken), self.assertRaises(ValueError):
                changes(broken, -1)
