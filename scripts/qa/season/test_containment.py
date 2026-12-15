import unittest
from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

from containment import AGES, PINE, compare_follow_up, compare_timing, hot_frames, response_plans, summarize


class ContainmentTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)

    def test_each_hot_site_belongs_to_exactly_one_step_record(self):
        path = self.root / "hot.txt"
        path.write_text("1 5:8192 8:16\n2\n")
        self.assertEqual(list(hot_frames(path, 2)), [(1, {5: 8192, 8: 16}), (2, {})])
        for text in ("1\n", "1 5:8192 5:16\n2\n", "1 5:15\n2\n", "1\n3\n"):
            path.write_text(text)
            with self.subTest(text=text), self.assertRaises(ValueError):
                list(hot_frames(path, 2))

    def test_a_hit_on_the_spread_step_is_distinct_from_an_earlier_or_later_hit(self):
        def cases(*times):
            return [dict(seed=i, firstSpread=t) for i, t in enumerate(times)]
        dry = cases(12, 13, 15, 17, 0)
        wet = cases(12, 13, 0, 20, 0)
        self.assertEqual(compare_timing(13, dry, wet),
                         {"before": "0/1", "same": "0/1", "later": "1/2", "never": "1/1"})
        for bad in (wet[:-1], list(reversed(wet)), cases(0, 13, 0, 20, 0)):
            with self.assertRaises(ValueError):
                compare_timing(13, dry, bad)

    def test_follow_up_only_credits_extra_water_against_the_matching_shorter_schedule(self):
        first = dict(seed=1, applied=1, firstSpread=11, remaining=3, lastFlame=60)
        extra = dict(first, applied=2, remaining=0, lastFlame=15)
        unused = dict(seed=2, applied=1, firstSpread=0, remaining=0, lastFlame=12)
        self.assertEqual(compare_follow_up([first, unused], [extra, unused], 16), (1, 1, 0))
        for change in (dict(applied=1), dict(applied=3), dict(seed=2), dict(firstSpread=13)):
            with self.subTest(change=change), self.assertRaises(ValueError):
                compare_follow_up([first], [dict(extra, **change)], 16)
        with self.assertRaisesRegex(ValueError, "extinction"):
            compare_follow_up([unused], [dict(unused, applied=2)], 16)

    def test_response_window_keeps_the_same_path_and_a_control_for_each_extra_delivery(self):
        fixed = {str(t): [(t, PINE)] if t else [] for t in AGES}
        path = "path@11186,10788"
        original = response_plans(fixed, path, window=False)
        plans = response_plans(fixed, path, window=True)
        self.assertEqual(list(original), ["0", "13", "13+14", "13+16", "13+20", "13+24", "13+14+16", "13+16+20"])
        self.assertEqual(plans["0"], [])
        self.assertEqual(plans["13+16+20"], original["13+16+20"])
        self.assertEqual(len(plans), 1 + (len(AGES) - 1) * 6)
        for name, hits in plans.items():
            if len(hits) <= 1:
                self.assertEqual(hits, fixed[name])
                continue
            prior, last = name.rsplit("+", 1)
            self.assertEqual(hits, plans[prior] + [(int(last), path)])
            self.assertLess(hits[-2][0], int(last))
        for first in AGES[1:]:
            gaps = {tuple(t - first for t, _ in hits[1:]) for hits in plans.values()
                    if hits and hits[0] == (first, PINE)}
            self.assertEqual(gaps, {(), (3,), (12,), (3, 7), (3, 13), (12, 22)})

    def test_do_not_count_reference_seed_or_drop_missing_doses(self):
        header = "seed,case,applied,firstSpread,peak,lastFlame,flameSteps,remaining,spent,reached\n"
        def pair(seed):
            return f"{seed},0,0,15,4,60,90,3,11,5\n{seed},13,1,0,1,12,12,0,5,1\n"
        trial = (None, 42, 60, {"0": [], "13": [(13, 11184)]})
        path = self.root / "results.csv"
        with patch("containment.seeds", return_value=[7]), patch("containment.COUNT", 1), redirect_stdout(StringIO()) as log:
            path.write_text(header + pair(42) + pair(7))
            summarize(self.root, "pine", trial)
            self.assertIn("13 of 1 no spread 1 out 1", log.getvalue())
            for bad in ("", pair(42), pair(7).replace("13,1,", "13,0,")):
                path.write_text(header + pair(42) + bad)
                with self.subTest(bad=bad), self.assertRaises(ValueError):
                    summarize(self.root, "pine", trial)
