import unittest

from sowing import JOB, SATCHEL, UNIT, carrier, changes


class SowingHistoryTest(unittest.TestCase):
    def test_paused_repaint_requires_cancellation_even_when_the_mark_is_back(self):
        job = {"Phase": 2, "OrderCell": 271429}
        worker = {
            JOB: job,
            SATCHEL: {"Storage": {"Goods": [UNIT]}},
            "BehaviorManager": {"RunningExecutorId": "FertilizerExecutor", "ReturnToBehavior": True},
        }
        rows = {"farmer": {"Components": worker}}
        carrier(rows)
        with self.assertRaises(ValueError):
            carrier(rows, cancelled=True)
        job["OrderCell"] = -1
        carrier(rows, cancelled=True)
        with self.assertRaises(ValueError):
            carrier(rows)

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
