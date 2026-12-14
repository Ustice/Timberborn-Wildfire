import unittest

from front import check_route


class RouteTests(unittest.TestCase):
    def test_route_requires_a_continuous_safe_walk_to_treatment(self):
        jobs = ["WardenExecutor", "WalkInsideExecutor"] + ["ApplyEffectExecutor"] * 95
        log = "\n".join(
            f"WARDEN_ROUTE elapsed={i} step={613 + i // 2} x={min(i, 2)} y=3 z=4 "
            f"risk=0 flame=0 before=True after=True job={job}" for i, job in enumerate(jobs))
        self.assertEqual(check_route(log, 613, (2, 3, 4)), (0, 3, 4))
        for old, new in [("elapsed=3 ", "elapsed=2 "), ("step=614", "step=616"), ("x=1", "x=7"),
                         ("before=True", "before=False"), ("after=True", "after=False"),
                         ("risk=0", "risk=2"), ("flame=0", "flame=1"), ("ApplyEffectExecutor", "Idle"),
                         ("x=2", "x=2.2")]:
            with self.subTest(old=old), self.assertRaises(ValueError):
                check_route(log.replace(old, new), 613, (2, 3, 4))
