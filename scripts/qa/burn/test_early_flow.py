from types import SimpleNamespace
from unittest import TestCase

from check import check_early_flow, check_spark
from snapshot import ROOT


ALERT = f"wildfire_timberborn_player_fire_alert_updated tick=1893 fire_started=1 focus_cell_index={ROOT} "


def pine(**changes):
    fields = dict(order=None, cells={ROOT: 0x1f08}, smoke=0, burning=set(), tick=1893)
    return SimpleNamespace(**(fields | changes))


def trace(steps):
    return "\n".join(f"BURN step={i} base={i in steps} middle=False top=False keeper=False dead=False active="
                      for i in range(121))


class EarlyFlowTests(TestCase):
    def test_water_arriving_on_the_spark_step_cancels_it(self):
        queued = pine(order="pine/5")
        check_spark("", ROOT, queued, pine(), 4)
        for change in (dict(order="pine"), dict(burning={ROOT}), dict(smoke=1), dict(cells={ROOT: 0x1308})):
            with self.subTest(change=change), self.assertRaises(ValueError):
                check_spark("", ROOT, queued, pine(**change), 4)
        with self.assertRaises(ValueError):
            check_spark(ALERT, ROOT, queued, pine(), 4)

    def test_water_arriving_one_step_later_allows_one_flash(self):
        queued = pine(order="pine/5")
        lit = pine(burning={ROOT}, cells={ROOT: 0x9328}, smoke=1)
        check_spark(ALERT, ROOT, queued, lit, 5)
        with self.assertRaises(ValueError):
            check_spark("", ROOT, queued, lit, 5)

    def test_only_a_thin_pulse_allows_a_second_step_of_flame(self):
        levels = {7: (.0084, "True"), 8: (.0601, "True")}
        for release, pulse, steps in [(4, False, []), (5, False, [6]), (5, True, [6, 7])]:
            with self.subTest(release=release, pulse=pulse):
                check_early_flow(trace(steps), levels, release, pulse)
                with self.assertRaises(ValueError):
                    check_early_flow(trace([*steps, 8]), levels, release, pulse)
        for changed in ({7: (.01, "True")}, {8: (.009, "True")}, {8: (.06, "False")}):
            with self.assertRaises(ValueError):
                check_early_flow(trace([6, 7]), levels | changed, 5, True)
