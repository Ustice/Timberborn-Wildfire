import unittest

from settled import audit


class SettledTests(unittest.TestCase):
    log = """wildfire_settled_plan_verified tick=8 reused=False
wildfire_owned_runtime_profile tick=9
wildfire_ash_sync_profile tick=9 settled=True
wildfire_settled_observation_verified tick=9
wildfire_settled_observation_verified tick=9
wildfire_settled_plan_verified tick=9 reused=True
wildfire_owned_runtime_profile tick=10
wildfire_ash_sync_profile tick=10 settled=False
wildfire_settled_observation_verified tick=11"""

    def test_pre_step_plans_and_post_step_observations(self):
        self.assertEqual(audit(self.log, 8, 10), dict(steps=2, reused_plans=1, fresh_plans=1,
                                                   ash_checks=1, safety_ticks=1))

    def test_rejects_off_by_one_missing_duplicate_and_inactive_probes(self):
        for invalid in (self.log.replace("tick=8", "tick=10"),
                        self.log.replace("settled=True", "settled=unknown"),
                        self.log.replace("settled=True", "settled=False"),
                        self.log.replace("observation_verified", "other"),
                        self.log + "\nwildfire_owned_runtime_profile tick=10"):
            with self.assertRaises(ValueError):
                audit(invalid, 8, 10)
