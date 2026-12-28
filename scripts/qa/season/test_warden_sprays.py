import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from grove import spray_plan
from ironfire import PINE
from pine import check_response


def water(cell):
    return f'wildfire_warden beaver=one phase=Returning cell={cell} status="Water applied"'


def step(tick):
    return f"wildfire_timberborn_runtime_dispatched game_update_id=0 tick={tick} delta_count=1"


class WardenSprayTest(unittest.TestCase):
    def test_late_panel_does_not_move_a_second_hit_on_the_same_tree(self):
        log = "\n".join([water(9), step(627),
                         "WARDEN tick=627 staff=1 reason=Applied panel=Returning",
                         "WARDEN tick=636 staff=1 reason=None panel=Carrying",
                         water(9), step(638), step(639),
                         "WARDEN tick=639 staff=1 reason=Applied panel=Returning"])
        with TemporaryDirectory() as name:
            self.assertEqual([(30, 9), (41, 9)], spray_plan(Path(name), log, 597))

    def test_a_panel_cannot_supply_a_missing_dispatch(self):
        log = water(9) + "\nWARDEN tick=638 staff=1 reason=Applied panel=Returning"
        with TemporaryDirectory() as name, self.assertRaisesRegex(ValueError, "Orphaned"):
            spray_plan(Path(name), log, 597)

    def test_panel_refresh_cannot_create_or_hide_a_receipt(self):
        panel = "WARDEN tick=639 staff=1 reason=Applied panel=Returning"
        log = "\n".join([water(42), step(638), panel, panel.replace("639", "640")])
        with TemporaryDirectory() as name:
            self.assertEqual([(41, 42)], spray_plan(Path(name), log, 597))
            for invalid in (panel, log.replace("Applied", "None"), log.replace("Water", "Foam")):
                with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                    spray_plan(Path(name), invalid, 597)

    def test_pine_quench_uses_the_dispatch_and_still_checks_the_panel(self):
        log = "\n".join(["WARDEN tick=2 phase=Approaching loaded=True reason=None panel=Carrying water to the fire.",
                         f'wildfire_warden beaver=one phase=AwaitingApplication cell={PINE} status="Applying water"',
                         water(PINE), step(5), step(6),
                         "WARDEN tick=6 phase=Returning loaded=False reason=Applied panel=Returning from the fire."])
        check_response(log, 1, 4, 5, near=True)
        with self.assertRaises(ValueError):
            check_response(log.replace("Returning from the fire.", "-"), 1, 4, 5, near=True)
