import base64
import hashlib
import json
from pathlib import Path
import struct
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import zipfile

from compare import audit_trial
from resumed_sweep import report


class ResumedSweepTests(unittest.TestCase):
    # Start four fifths of the way to the next fire step. The first native
    # tick dispatches. A new world would place the same cost between steps.
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = self.folder = Path(temp.name) / "trial"
        (root / "copy").mkdir(parents=True)
        save = root / "copy/trial.timber"
        header = base64.b64encode(struct.pack("<6I", 4, 1, 50, 50, 33, 91)).decode()
        runtime = {"Snapshot": "WF\t2\nOWNED\t" + header, "FirePhaseTicks": 8_000_000}
        with zipfile.ZipFile(save, "w") as archive:
            archive.writestr("world.json", json.dumps({"Singletons": {"WildfireRuntime": runtime}}))
        self.seal = hashlib.sha256(save.read_bytes()).hexdigest()
        (root / "local-source").write_text(self.seal)
        (root / "baseline").write_text("wildfire")
        (root / "speed-sweep").write_text("96")
        (root / "tick-phases").write_text("1")
        (root / "game.log").write_text(
            "Starting game version test\nModded: true\n- Wildfire (v1)\n"
            "wildfire_timberborn_gpu_indirect_renderer_seeded tick=91 cell_count=82500\n"
            "wildfire_timberborn_runtime_initialize_completed status=ready width=50\n"
            "wildfire_timberborn_runtime_ready compatibility_probe_status=compatible degraded_features=none\n"
            "BASELINE start screen\nBASELINE local origin=300 speed=1\nBASELINE population samples=289\n"
            "BASELINE complete ticks=288 frames=289\nwildfire_timberborn_gpu_simulator_disposed tick=264 pending=0\n")
        (root / "population.tsv").write_text("".join(f"{i}\t10\t2\t1\n" for i in range(289)))
        native = ["frequency\t1000", "0\t0\t0\t0\t1\t0"]
        unity = ["0 0 16000"]
        stamps = []
        for tick in range(1, 289):
            start = (tick - 1) * 40
            cost = 19 if tick % 5 in (1, 2, 4) else 1
            stamps.append(f"{tick} {start} {start+1} {start+cost} 25")
            native.append(f"{tick}\t{start+40}\t{tick}\t{tick}\t1\t0")
            unity.append(f"{tick} {tick} 40000")
        for name, rows in (("native", native), ("phases", stamps), ("unity", unity)):
            (root / (name + ".tsv")).write_text("\n".join(rows))
        scripts = root / "probe/Scripts"
        scripts.mkdir(parents=True)
        for dll in ("FrameRecorder", "Wildfire.Core", "Wildfire.Timberborn"):
            (scripts / (dll + ".dll")).touch()
        # Keep source, log and timing checks. The synthetic trial has no installed package.
        for target in ("recording.check_archive", "recording.check_package"):
            mock = patch(target)
            mock.start()
            self.addCleanup(mock.stop)

    def test_saved_schedule_labels_all_three_speeds_and_cannot_enter_cold_comparison(self):
        result = report(self.folder)
        self.assertEqual((result["savedStep"], result["phase"], result["finalStep"]), (91, 4, 264))
        for group in result["phases"]:
            self.assertEqual(group["mediansMs"]["regularToScheduling"], 19 if group["due"] else 1)
        with self.assertRaisesRegex(ValueError, "restored GPU tick"):
            audit_trial(self.folder, "wildfire", 288, local_source=self.seal, sweep=True)

    def test_changed_source_and_incomplete_observations_fail(self):
        for filename, error in (("local-source", "Input changed"), ("population.tsv", "Incomplete population"),
                                ("presentation", "Incomplete presentation")):
            path = self.folder / filename
            previous = path.read_text() if path.exists() else None
            path.write_text("a" * 64 if filename == "local-source" else "")
            with self.subTest(filename=filename), self.assertRaisesRegex(ValueError, error):
                report(self.folder)
            if previous is not None:
                path.write_text(previous)

    def test_opening_and_final_step_must_both_match(self):
        path = self.folder / "game.log"
        log = path.read_text()
        for bad in (log.replace("tick=91", "tick=90"), log.replace("tick=264", "tick=263")):
            path.write_text(bad)
            with self.assertRaisesRegex(ValueError, "GPU tick"):
                report(self.folder)
