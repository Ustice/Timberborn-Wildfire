import unittest

from frames import Interval
from paired_steps import isolated, pairs


class PairedStepTests(unittest.TestCase):
    def test_keeps_original_tick_numbers_and_requires_same_change_reason(self):
        step = Interval(123, 1, 101, 0, 0)
        rows = [step, step._replace(steps=2), step._replace(capture=1), step._replace(collections=1),
                step, step]
        reasons = ["None"] * 5 + ["Harvest", "Membership"]
        single = isolated(rows, [dict(tick=i, layout_change=why) for i, why in enumerate(reasons, 10)])
        self.assertEqual(set(single), {10, 15, 16})
        faster = step._replace(ms=100, dispatch_ms=82)
        other = {10: ("None", faster), 11: ("None", faster), 15: ("Membership", faster), 16: ("Membership", step)}
        self.assertEqual(pairs(single, other), {False: [(step, faster)], True: [(step, step)]})
