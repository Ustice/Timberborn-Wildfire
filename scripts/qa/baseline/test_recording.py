import hashlib
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from compare import audit


class RecordingTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = self.folder = Path(temp.name) / "trial"
        for name in ("copy", "completed-lock", "probe/Scripts"):
            (root / name).mkdir(parents=True)
        (root / "copy/trial.timber").write_bytes(b"save")
        (root / "completed-lock/lock.json").write_text('{"branch":"experimental"}')
        (root / "baseline").write_text("control")
        (root / "local-source").write_text(hashlib.sha256(b"save").hexdigest())
        (root / "speed-sweep").write_text("96")
        (root / "probe/manifest.json").write_text('{"Version":"0.1.0.0"}')
        (root / "probe/Scripts/FrameRecorder.dll").touch()
        (root / "native.tsv").write_text("frequency\t1000\n0\t1\t0\t0\t1\t0\n1\t20\t1\t1\t1\t0\n")
        self.receipt = dict(branch="experimental", build="123", manifest="234", managedSha256="a"*64,
                            managedCount=345, version="1.1.2.9", recorder="0.1.0.0")
        self.log = ("Starting game version 1.1.2.9\nModded: true\n- Frame Recorder (v0.1.0.0)\n"
                    "Opening file: /test/ExperimentalSaves/trial/trial.timber\n"
                    "BASELINE start 1920x1080 vsync=1\nBASELINE complete ticks=1 frames=2\n")

    def read(self, log=None, **changes):
        (self.folder / "steam-build.json").write_text(json.dumps({**self.receipt, **changes}))
        (self.folder / "game.log").write_text(log or self.log)
        with patch("subprocess.run"):  # No native installation in this fixture.
            return audit(self.folder, "control", 1, local_source=(self.folder / "local-source").read_text(), sweep=True)

    def test_pinned_recorder_must_match_the_launch_and_actual_save(self):
        self.assertEqual(self.read()[1][-1].last, 1)
        for change in (dict(branch="public"), dict(recorder="0.1.0.1"), dict(version="1.1.2.8"),
                       dict(managedSha256="incomplete"), dict(managedCount=True),
                       dict(log=self.log.replace("trial.timber", "other.timber"))):
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.read(**change)

    def test_only_one_exact_completion_can_close_the_recording(self):
        for log in (self.log.replace("frames=2", "frames=20"), self.log + "BASELINE complete ticks=1 frames=2\n",
                    self.log + "BASELINE start 1920x1080 vsync=1\n"):
            with self.subTest(log=log), self.assertRaises(ValueError):
                self.read(log)

    def test_speed_marker_must_match_the_segment_length(self):
        (self.folder / "speed-sweep").write_text("32")
        with self.assertRaises(ValueError):
            self.read()
