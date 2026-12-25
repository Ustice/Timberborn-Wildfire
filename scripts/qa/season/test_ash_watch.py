from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from ash import harvest_day, wait_reasons


def dispatch(tick):
    return f"wildfire_timberborn_runtime_dispatched game_update_id={tick} tick={tick} delta_count=0\n"


class AshWatchTests(unittest.TestCase):
    def test_quit_dispatch_follows_the_saved_day(self):
        with TemporaryDirectory() as name:
            folder = Path(name)
            finish = "SEASON finished day=219\n"
            day = dispatch(11) + dispatch(12)
            self.assertEqual(harvest_day(folder, day + finish + dispatch(13), 219, 10, 12), day)
            for log in (day, day + finish.replace("219", "2190"), day + dispatch(13) + finish,
                        dispatch(11) + finish + dispatch(12), dispatch(11) + day + finish):
                with self.subTest(log=log), self.assertRaises(ValueError):
                    harvest_day(folder, log, 219, 10, 12)

    def test_only_the_watched_gatherer_can_explain_an_idle_day(self):
        observed = """wildfire_ash_harvest_wait workplace=a reason=unsafe_route
wildfire_fertilizer_wait workplace=a reason=no_clean_ash_target
wildfire_ash_harvest_wait workplace=ab reason=no_ash_capacity
wildfire_ash_harvest_wait workplace=a reason=no_contaminated_ash_target
wildfire_ash_harvest_wait workplace=b reason=no_clean_ash_target
wildfire_ash_harvest_wait workplace=a reason=unsafe_route"""
        self.assertEqual(wait_reasons(observed, "a"), {"unsafe_route", "no_contaminated_ash_target"})
        self.assertEqual(wait_reasons(observed, "ab"), {"no_ash_capacity"})
        self.assertEqual(wait_reasons(observed, "c"), set())
