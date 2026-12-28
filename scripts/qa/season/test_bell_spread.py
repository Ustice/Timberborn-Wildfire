import base64
import json
import struct
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace

from bell_resume import check_trace
from bell_spread import PINE, SEED, SPREAD_SEED, check_bucket, loaded_at_handoff, reseed
from check import CELLS, check_player, digest
from player_receipt import check_package


class SpreadTest(unittest.TestCase):
    def test_simultaneous_throws_each_need_burning_fuel_before_and_water_after(self):
        def frame(tick, a, b):
            return struct.pack("<qiHiHi", tick, 0, a, 1, b, -1)

        def state(tick, a, b):
            return SimpleNamespace(tick=tick, cells=(a, b) + (0,) * (CELLS - 2))

        with TemporaryDirectory() as name:
            folder = Path(name)
            trace = folder / "fire-cells.bin"
            flame, water = (1 << 13) | 1, 1 << 10
            first = state(5, flame, flame)
            start = frame(5, flame, flame)
            throws = [(6, 0), (6, 1)]
            trace.write_bytes(start + frame(6, water, water))
            check_trace(folder, first, state(6, water, water), throws, False)
            for a, b in [(0, water), (water, 0)]:
                trace.write_bytes(start + frame(6, a, b))
                with self.assertRaisesRegex(ValueError, "Missing water"):
                    check_trace(folder, first, state(6, a, b), throws, False)

            # Both impacts are wet, but the second target had already exhausted its fuel.
            spent = 1 << 13
            trace.write_bytes(frame(5, flame, spent) + frame(6, water, water))
            with self.assertRaisesRegex(ValueError, "burning fuel"):
                check_trace(folder, state(5, flame, spent), state(6, water, water), throws, False)

    def test_only_the_four_seed_bytes_can_change(self):
        header = struct.pack("<7I", 4, 1, 50, 50, 33, PINE.hit, SEED)
        def world(raw):
            encoded = "WF\t2\nOWNED\t" + base64.b64encode(raw + b"world").decode()
            return json.dumps({"Singletons": {"WildfireRuntime": {"Snapshot": encoded}}}).encode()

        changed = reseed(world(header))
        self.assertEqual(changed, world(header[:24] + struct.pack("<I", SPREAD_SEED)))
        with self.assertRaisesRegex(ValueError, "Unexpected snapshot"):
            reseed(changed)

    def test_a_new_pickup_cannot_stand_in_for_a_redirected_bucket(self):
        loaded = ("11", "b", "ApproachingFire", "True", "True", "True", "-", "-", "Inactive")
        first = ("13", "a", "Returning", "False", "True", "False", "34,23,4", "-", "Inactive")
        second = ("16", "b", "Returning", "False", "True", "False", "34,24,4", "-", "Inactive")
        self.assertEqual(loaded_at_handoff([loaded, first, second], {"a", "b"}, 1, 2), "b")
        with self.assertRaisesRegex(ValueError, "earlier"):
            loaded_at_handoff([first, ("14", *loaded[1:]), second], {"a", "b"}, 0, 2)
        with self.assertRaisesRegex(ValueError, "Lost"):
            loaded_at_handoff([loaded, first, ("14", "b", "Returning", *loaded[3:]), second], {"a", "b"}, 1, 3)

    def test_save_can_fall_on_either_side_of_reaiming(self):
        plan = dict(Bell="bell", Donor="work", Origin=0, Approach=2, Rerouted=False, Hours=.5)
        recovery = {"Assigned": True}
        saved = (plan, recovery, [])
        trip = dict(plan, FireCell=PINE.cell, Phase=6, WaterSortie=True, ReturnOnly=False, Cancel=False)
        data = {"Wildfire.BorrowedDutyExecutor": trip, "Wildfire.BorrowedReturn": recovery,
                "Inventory:Wildfire.WardenEquipment": {"Storage": {"Goods": [{"Good": "Water", "Amount": 1}]}}}
        check_bucket(data, saved, 11234)
        trip.update(FireCell=11234, Hours=.6)
        check_bucket(data, saved, 11234)
        for edit in (dict(Rerouted=True), dict(Approach=3), dict(Hours=.1), dict(FireCell=0), dict(Cancel=True)):
            with self.assertRaisesRegex(ValueError, "changed trip"):
                check_bucket({**data, "Wildfire.BorrowedDutyExecutor": {**trip, **edit}}, saved, 11234)


class PlayerProbeTest(unittest.TestCase):
    def test_only_the_observer_can_supplement_the_player_files(self):
        with TemporaryDirectory() as name:
            folder = Path(name)
            probe = folder / "probe"
            (probe / "Scripts").mkdir(parents=True)
            files = {}
            for path in ("manifest.json", "Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll"):
                (probe / path).write_text('{"Version":"0.1.0.44"}' if path == "manifest.json" else path)
                files[path] = digest(probe / path)
            (folder / "player-package.json").write_text(json.dumps(files))
            (probe / "Scripts/SeasonObserver.dll").touch()
            log = folder / "game.log"
            active = "Modded: true, official\n- Wildfire (v0.1.0.44)\n"
            preview = "- Wildfire Asset Preview (v0.1.0)\n"
            for invalid in (active.replace(".44", ".43"), "Modded: true\n" + preview,
                            active + "- Wildfire (v0.1.0.44)\n", active + active, "Startup interrupted"):
                log.write_text(invalid)
                with self.assertRaisesRegex(ValueError, "active"):
                    check_player(folder)
            log.write_text(active + preview)
            self.assertEqual(check_player(folder), files)
            warden = probe / "Scripts/WardenObserver.dll"
            season = probe / "Scripts/SeasonObserver.dll"
            season.rename(warden)
            with self.assertRaisesRegex(ValueError, "differs"):
                check_player(folder)
            self.assertEqual(check_package(folder, "WardenObserver"), files)
            warden.rename(season)
            extra = probe / "Scripts/Other.dll"
            extra.touch()
            with self.assertRaisesRegex(ValueError, "differs"):
                check_player(folder)
            extra.unlink()
            (probe / "Scripts/Wildfire.Core.dll").write_text("changed")
            with self.assertRaisesRegex(ValueError, "differs"):
                check_player(folder)
