import json
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from ash import harvest_day
from check import digest, observed_steps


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
