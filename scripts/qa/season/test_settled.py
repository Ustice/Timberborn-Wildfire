import unittest

from settled import audit, audit_residents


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

    def test_paired_resident_checks_must_cover_the_entire_window(self):
        log = "wildfire_resident_projection tick=9 checked=2\nwildfire_resident_projection tick=10 checked=7"
        self.assertEqual(audit_residents(log, 8, 10), dict(steps=2, checks=9, peak=7))
        for invalid in (log.replace("tick=9", "tick=10"), log.replace("checked=2", "checked=0"),
                        log + "\nResident projection mismatch", log + "\nResident population differs",
                        log.splitlines()[0]):
            with self.assertRaises(ValueError):
                audit_residents(invalid, 8, 10)

    def test_rejects_off_by_one_missing_duplicate_and_inactive_probes(self):
        for invalid in (self.log.replace("tick=8", "tick=10"),
                        self.log.replace("settled=True", "settled=unknown"),
                        self.log.replace("settled=True", "settled=False"),
                        self.log.replace("observation_verified", "other"),
                        self.log + "\nwildfire_owned_runtime_profile tick=10"):
            with self.assertRaises(ValueError):
                audit(invalid, 8, 10)
