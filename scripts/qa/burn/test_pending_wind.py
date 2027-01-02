from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest import TestCase
from zipfile import ZipFile

from pending_wind import change, check_reload, reviewed


class PendingWindTests(TestCase):
    def test_wind_matches_native_direction_in_map_coordinates(self):
        snapshot = SimpleNamespace(trees={3: "pine"}, wind={
            "WindDirection": {"X": 0.3, "Y": -0.4}, "WindStrength": 0.2
        }, order="pine/3")
        self.assertFalse(reviewed(snapshot, 3))
        snapshot.order = "pine/3/0.6/0.8/0.2"
        self.assertTrue(reviewed(snapshot, 3))
        snapshot.order += "/smoke"
        self.assertTrue(reviewed(snapshot, 3))
        snapshot.order = "pine/3/0.6/0.8/0.2/5"
        self.assertTrue(reviewed(snapshot, 3))
        for remaining in range(5):
            snapshot.order = "pine/3/0.6/0.8/0.2" + (f"/{remaining}" if remaining else "")
            self.assertTrue(reviewed(snapshot, 3, remaining=remaining))
            with self.assertRaises(ValueError):
                reviewed(snapshot, 3, remaining=(remaining + 1) % 5)
            if remaining:
                with self.assertRaises(ValueError):
                    reviewed(snapshot, 3)
        for suffix in ("0", "-1", "03", "3/5"):
            snapshot.order = f"pine/3/0.6/0.8/0.2/{suffix}"
            with self.assertRaises(ValueError):
                reviewed(snapshot, 3)
        for order in ("pine/3/0.6/0.8/0.2/6", "pine/3/0.6/0.8/0.2/bad", "pine/3/0.6/-0.8/0.2", "pine/3/0.6/0.8/0.3", "pine/3/NaN/0.8/0.2",
                      "pine/4/0.6/0.8/0.2", "pine/3/0.6/0.8", "other/3"):
            with self.subTest(order=order), self.assertRaises(ValueError):
                snapshot.order = order
                reviewed(snapshot, 3)

    def test_only_wind_schedule_can_change(self):
        with TemporaryDirectory() as directory:
            source = Path(directory) / "original"
            output = Path(directory) / "copy"
            held = b'{"WindService":{"NextWindChangeTime":7.0}}'
            for path, world, extra in [(source, held, b"unchanged"), (output, held.replace(b"7.0", b"0.0"), b"altered")]:
                with ZipFile(path, "w") as archive:
                    archive.writestr("world.json", world)
                    archive.writestr("extra", extra)
            with self.assertRaisesRegex(ValueError, "more than the wind schedule"):
                change(source, output)
            with self.assertRaises(FileExistsError):
                change(source, output, create=True)
            output.unlink()
            original = source.read_bytes()
            change(source, output, create=True)
            self.assertEqual(source.read_bytes(), original)
            with ZipFile(output) as archive:
                self.assertEqual(archive.read("world.json"), b'{"WindService":{"NextWindChangeTime":0.0}}')
                self.assertEqual(archive.read("extra"), b"unchanged")
            with self.assertRaisesRegex(ValueError, "held native wind"):
                change(output, source)

    def test_mid_smoke_reload_keeps_the_original_fire_clock_and_wisp(self):
        wind = dict(WindDirection={"X": 1, "Y": 0}, WindStrength=0.4, NextWindChangeTime=7)
        site = "pine/21023/1/0/0.4"
        anchor = SimpleNamespace(tick=1887, native_tick=4496, phase=2_000_000,
                                 order=site + "/5", wind=wind, trees={21023: "pine"})
        before = SimpleNamespace(tick=1889, native_tick=4499, phase=0, order=site + "/3",
                                 wind=wind, trees=anchor.trees, cells=(8,), transport=(8,), smoke=1, burning=set())
        paused = dict(vars(before), wind=dict(wind, NextWindChangeTime=0))
        check_reload(anchor, before, SimpleNamespace(**paused), mid_smoke=True)
        for key, wrong in dict(tick=1888, native_tick=4498, phase=2_000_000, order=site + "/5",
                               wind=wind, trees={21023: "other"}, cells=(7,), transport=(0,)).items():
            with self.subTest(key=key), self.assertRaises(ValueError):
                check_reload(anchor, before, SimpleNamespace(**{**paused, key: wrong}), mid_smoke=True)
        for corrupt in [dict(order=site + "/4"), dict(smoke=0), dict(phase=1)]:
            changed = SimpleNamespace(**{**vars(before), **corrupt})
            with self.subTest(source=corrupt), self.assertRaises(ValueError):
                check_reload(anchor, changed, SimpleNamespace(**{**paused, **corrupt}), mid_smoke=True)
