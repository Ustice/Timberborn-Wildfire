from types import SimpleNamespace
from unittest import TestCase

from check import check_spark
from flood import check_early_flow, final_fuel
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

    def test_same_release_has_different_consequences_after_the_smoke_lead_in(self):
        grove = (21022, ROOT, 21122, 21123)
        def remaining(release):
            return sum(sum(final_fuel(queued, release, tree)) for tree in grove)

        def fuel(tree):
            return (8, 0, 0) if tree == 21122 else (8, 8, 8)

        queued = pine(order="pine/5", growth=True, fuel=fuel)
        self.assertEqual([remaining(step) for step in (4, 5, 25, 30)], [80, 80, 79, 23])
        queued.order = "pine"
        self.assertEqual([remaining(step) for step in (5, 25)], [79, 24])
        queued.growth = False
        self.assertEqual(remaining(25), 16)
