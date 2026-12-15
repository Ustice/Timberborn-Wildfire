import unittest

from foam import committed_ticks, receipts, verify_tanks


def trial(cancel=False):
    log = []
    stock = 5

    def observe(tick, phase, full, reason="Applied"):
        log.append(f"WARDEN tick={tick} staff=1 stock={stock} fetching=False phase={phase} loaded={full} reason={reason} panel=label")

    def spray(tick, kind):
        phase = "Retargeting" if kind == "Foam" else "Returning"
        log.append(f'wildfire_warden beaver=one phase={phase} cell=123 status="{kind} applied"')
        log.append(f"wildfire_timberborn_runtime_dispatched game_update_id=0 tick={tick} delta_count=1")
        if kind == "Foam":
            observe(tick, "Approaching", True, "None")
        else:
            observe(tick, phase, False)

    for trip in range(5 + int(cancel)):
        tick = 10 * trip
        stock -= 1
        if trip < 4:
            spray(tick, "Foam")
            if cancel and trip == 1:
                observe(tick+1, "Returning", True, "TargetUnavailable")
                stock += 1
                observe(tick+2, "Fetching", False, "None")
                continue
        spray(tick+5, "Water")
    return "\n".join(log)


class TankTest(unittest.TestCase):
    def check(self, log):
        verify_tanks(log, receipts(log), committed_ticks(log))

    def test_delivery_can_retarget_between_rendered_samples(self):
        self.check(trial())
        self.check(trial(cancel=True))

    def test_abort_cannot_hide_lost_water(self):
        with self.assertRaisesRegex(ValueError, "verified return"):
            self.check(trial(True).replace("tick=12 staff=1 stock=4", "tick=12 staff=1 stock=3"))

    def test_no_water_returned_by_foam_application(self):
        with self.assertRaisesRegex(ValueError, "equipment balance"):
            self.check(trial().replace("tick=0 staff=1 stock=4", "tick=0 staff=1 stock=5"))
