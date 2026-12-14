import unittest

from rest import audit, KERNEL, PROOF, REST


def fixture(verify=False):
    lines = []
    for tick in (1, 2):
        matched = tick == 1
        if matched:
            lines.append(f"{PROOF if verify else REST} tick={tick}")
        if verify or not matched:
            lines.append(f"{KERNEL} kernel=SimulateFullGrid tick={tick}")
        lines.append(f"wildfire_timberborn_dispatch_completed tick={tick} delta_count={tick-1}")
        lines.append(f"wildfire_owned_runtime_profile tick={tick} native_pure_plan={matched} "
                     f"layout_reused={matched} native_projection_reused={matched} native_full_audit={verify or not matched}")
    return "\n".join(lines)


class TestRest(unittest.TestCase):
    def test_production_and_verification_cover_the_same_ticks(self):
        self.assertEqual(audit(fixture(), 0, 2)["stationary"], 1)
        self.assertEqual(audit(fixture(True), 0, 2, True)["verified_predictions"], 1)
        with self.assertRaises(ValueError):
            audit(fixture(), 0, 2, True)

    def test_reject_gaps_overlap_false_rest_and_wrong_audit_scope(self):
        log = fixture()
        for changed in (
            log.replace(REST, "unknown"),
            log + f"\n{KERNEL} kernel=SimulateFullGrid tick=1",
            log + "\nINCIDENT tick=1 heat=1 smoke=0 flames=0",
            log.replace("delta_count=0", "delta_count=2"),
            log.replace("native_projection_reused=True", "native_projection_reused=False"),
            log.replace("native_full_audit=True", "native_full_audit=False"),
            log.replace("native_pure_plan=True", "stationary_reconciled=True native_pure_plan=True"),
        ):
            with self.assertRaises(ValueError):
                audit(changed, 0, 2)
