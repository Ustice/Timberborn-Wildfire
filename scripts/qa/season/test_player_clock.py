import json
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from ash import harvest_day
from check import digest, observed_steps
from fire_clock import Clock, check_clock, check_elapsed


class PlayerClockTests(unittest.TestCase):
    def test_player_archive_requires_actual_events_and_preserves_gaps_for_the_audit(self):
        with TemporaryDirectory() as name:
            folder = Path(name)
            log = "wildfire_timberborn_runtime_dispatched game_update_id=2 tick=1 delta_count=0"
            self.assertEqual(observed_steps(folder, log), [(2, 1)])

            probe = folder / "probe"
            (probe / "Scripts").mkdir(parents=True)
            files = {}
            for path in ("manifest.json", "Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll"):
                (probe / path).write_text('{"Version":"0.1.0.44"}' if path == "manifest.json" else path)
                files[path] = digest(probe / path)
            (probe / "Scripts/SeasonObserver.dll").touch()
            (folder / "player-package.json").write_text(json.dumps(files))
            (folder / "game.log").write_text("Modded: true, official\n- Wildfire (v0.1.0.44)\n")
            trace = folder / "player-dispatch.tsv"
            trace.write_text("2\t1\n5\t3\n5\t3\n")
            self.assertEqual(observed_steps(folder, ""), [(2, 1), (5, 3), (5, 3)])
            with self.assertRaisesRegex(ValueError, "routine"):
                observed_steps(folder, log)
            trace.write_text("2\t1\n")
            finish = "SEASON finished day=219\n"
            self.assertEqual(harvest_day(folder, finish, 219, 0, 1), "")
            with self.assertRaisesRegex(ValueError, "routine"):
                harvest_day(folder, finish + log, 219, 0, 1)
            for invalid in ("", "2\t1\n5\t", "2 1\n"):
                trace.write_text(invalid)
                with self.assertRaisesRegex(ValueError, "Invalid player clock"):
                    observed_steps(folder, "")

    def test_saved_remainder_places_first_completion_on_second_update(self):
        start = Clock(553, 2_000_000, 165939)
        next_step = Clock(554, 4_000_000, 165941)
        end = Clock(555, 0, 165942)
        events = [(2, 554), (3, 555)]
        check_clock(start, [next_step, end], events)
        for changed in (events[1:], events + events[-1:], [(1, 554), (3, 555)]):
            with self.subTest(events=changed), self.assertRaisesRegex(ValueError, "fire completion"):
                check_clock(start, [next_step, end], changed)
        with self.assertRaisesRegex(ValueError, "clock drifted"):
            check_clock(start, [next_step._replace(phase=0), end], events)

    def test_only_historical_checkpoints_can_skip_the_trace(self):
        start = Clock(553, 2_000_000, 165939)
        # A legitimate paused replay has a recorded but empty schedule.
        check_elapsed(start, start, [])
        check_clock(start, [start], None)
        with self.assertRaisesRegex(ValueError, "dispatch"):
            check_elapsed(start, start, None)
        with self.assertRaisesRegex(ValueError, "clock drifted"):
            check_clock(start, [Clock(554, 4_000_000, 165941), start], None)
