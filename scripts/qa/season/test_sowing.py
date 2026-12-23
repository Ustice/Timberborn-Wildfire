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
