import unittest

from sowing import changes


class SowingHistoryTest(unittest.TestCase):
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
