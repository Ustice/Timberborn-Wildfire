import base64
from contextlib import closing
import hashlib
import json
from pathlib import Path
import shutil
import sqlite3
import struct
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
import zipfile

from compare import audit_trial
import frame_windows
import phases
from resumed_sweep import report
import sweep_index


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

    def check_automatic_clock(self, expected):
        windows = frame_windows.read(self.folder, 288)
        stamps = phases.read(self.folder)
        self.assertEqual([w.tick for w in windows if w.due], [t for t in expected if t < 288])
        self.assertEqual([i for i, r in enumerate(stamps, 1) if r["due"]], expected)

    def test_standalone_readers_use_the_same_saved_phase_on_both_arms(self):
        expected = [i for i in range(1, 289) if i % 5 in (1, 2, 4)]
        self.check_automatic_clock(expected)
        (self.folder / "baseline").write_text("control")
        self.check_automatic_clock(expected)

    def test_standalone_reader_rejects_unpinned_local_save_and_altered_cadence(self):
        (self.folder / "local-source").unlink()
        with self.assertRaisesRegex(ValueError, "Input changed"):
            frame_windows.read(self.folder, 288)
        (self.folder / "paired-ticks").write_text("1200")
        with self.assertRaisesRegex(ValueError, "standard fire cadence"):
            phases.read(self.folder)

    def test_standalone_readers_distinguish_cold_world_from_missing_or_invalid_evidence(self):
        save = self.folder / "copy/trial.timber"
        seal = self.folder / "local-source"
        with zipfile.ZipFile(save, "w") as archive:
            archive.writestr("world.json", '{"Singletons":{}}')
        with self.assertRaisesRegex(ValueError, "Input changed"):
            frame_windows.read(self.folder, 288)
        seal.write_text(hashlib.sha256(save.read_bytes()).hexdigest())
        self.check_automatic_clock([i for i in range(1, 289) if i % 5 in (0, 2, 4)])
        with self.assertRaisesRegex(ValueError, "saved owned simulation"):
            report(self.folder)
        with zipfile.ZipFile(save, "w") as archive:
            archive.writestr("world.json", '{"Singletons":{"WildfireRuntime":{}}}')
        seal.write_text(hashlib.sha256(save.read_bytes()).hexdigest())
        with self.assertRaisesRegex(ValueError, "saved owned simulation"):
            phases.read(self.folder)

    def previous(self):
        return shutil.copytree(self.folder, self.folder.parent / "previous" / self.folder.name)

    def test_build_comparison_uses_saved_phase_and_complete_same_speed_periods(self):
        previous = self.previous()
        # Only tick 1 is slower in the previous run. This is a scheduled
        # tick on this save and a between-step tick on a new map.
        stamps = previous / "phases.tsv"
        stamps.write_text(stamps.read_text().replace("1 0 1 19 25", "1 0 1 24 25"))
        frames = self.folder / "unity.tsv"
        frames.write_text(frames.read_text().replace("40000", "16000"))
        delta = report(self.folder, previous)["changeFromPrevious"]
        self.assertEqual(delta["scheduled"]["all"]["faster"], 1)
        self.assertEqual(delta["between"]["all"]["faster"], 0)
        self.assertEqual(delta["firePeriods"]["all"]["previousOnlyOver25"], 168)
        self.assertEqual([r["count"] for r in delta["firePeriods"]["bySpeed"]], [56, 56, 56])

    def use_plain_speeds(self):
        for name in ("tick-phases", "phases.tsv"):
            (self.folder / name).unlink()

    def test_plain_speeds_keep_saved_frame_groups_without_inventing_phase_costs(self):
        timed = report(self.folder)
        self.use_plain_speeds()
        plain = report(self.folder)
        del timed["phases"]
        self.assertEqual(plain, timed)

        previous = self.previous()
        frames = self.folder / "unity.tsv"
        frames.write_text(frames.read_text().replace("2 2 40000\n", "2 2 16000\n"))
        delta = report(self.folder, previous)["changeFromPrevious"]
        self.assertEqual(delta["scheduled"]["all"]["previousOnlyOver25"], 1)
        self.assertEqual(delta["between"]["all"]["previousOnlyOver25"], 0)
        self.assertEqual(delta["firePeriods"]["bySpeed"][0]["previousOnlyOver25"], 1)
        for group in ("scheduled", "between"):
            for row in [delta[group]["all"], *delta[group]["bySpeed"]]:
                self.assertNotIn("medianChangeMs", row)
                self.assertNotIn("faster", row)

    def test_plain_speeds_reject_mixed_or_incomplete_instrumentation(self):
        previous = self.previous()
        self.use_plain_speeds()
        for a, b in ((self.folder, previous), (previous, self.folder)):
            with self.assertRaisesRegex(ValueError, "phase recording"):
                report(a, b)
        for name in ("tick-phases", "phases.tsv", "step-times.tsv"):
            path = self.folder / name
            path.touch()
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, "phase recording|step instrumentation"):
                report(self.folder)
            path.unlink()
        (self.folder / "presentation").write_text("1")
        (self.folder / "presentation.tsv").touch()
        with self.assertRaisesRegex(ValueError, "presentation recording"):
            report(self.folder)

    def test_plain_speeds_still_need_one_frame_per_native_tick(self):
        self.use_plain_speeds()
        native = self.folder / "native.tsv"
        native.write_text(native.read_text().replace("1\t40\t1\t1", "1\t40\t2\t2"))
        with self.assertRaisesRegex(ValueError, "Multiple ticks per frame"):
            report(self.folder)

    def test_collection_gaps_keep_each_runs_clock_and_callback_order(self):
        previous = self.previous()
        native = previous / "native.tsv"
        rows = native.read_text().splitlines()
        rows[2:] = [row.rsplit("\t", 1)[0] + "\t1" for row in rows[2:]]
        native.write_text("\n".join(rows))
        result = report(self.folder, previous)
        # Saved phase four schedules the first tick. A fresh clock would miss it.
        self.assertEqual(result["collectionGaps"], dict(wildfire=[], previous=[
            dict(interval=1, fromTick=0, toTick=1, scheduledSteps=1, gapMs=40, collections=1)
        ]))

    def test_previous_copy_must_match_the_shared_source_even_if_its_label_matches(self):
        previous = self.previous()
        save = previous / "copy" / "trial.timber"
        save.write_bytes(save.read_bytes() + b"extra")
        with self.assertRaisesRegex(ValueError, "Input changed"):
            report(self.folder, previous)

    def test_build_comparison_rejects_unmatched_conditions(self):
        previous = self.previous()
        for name, old, new, error in [
                ("local-source", self.seal, "b" * 64, "Different local sources"),
                ("population.tsv", "145\t10", "145\t11", "population at tick 145"),
                ("game.log", "origin=300", "origin=301", "work schedule"),
                ("game.log", "start screen", "start other", "build or display"),
                ("native.tsv", "4\t160\t4\t4\t1", "4\t160\t4\t4\t0", "work schedule")]:
            path = previous / name
            original = path.read_text()
            with self.subTest(name=name, change=new):
                path.write_text(original.replace(old, new))
                with self.assertRaisesRegex(ValueError, error):
                    report(self.folder, previous)
            path.write_text(original)

    def test_changed_source_and_incomplete_observations_fail(self):
        for filename, error in (("local-source", "Input changed"), ("population.tsv", "Incomplete population"),
                                ("presentation", "incomplete presentation")):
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

    def index_inputs(self):
        # The real archive and package audits are tested separately.
        root = self.folder
        (root / "player-package.json").write_text("{}")
        (root / "probe/manifest.json").write_text('{"Version":"1"}')
        (root / "completed-lock").mkdir()
        (root / "completed-lock/lock.json").write_text('{"branch":"experimental"}')
        build = dict(branch="experimental", build="1", manifest="2", managedSha256="b"*64,
                     managedCount=10, version="test")
        (root / "steam-build.json").write_text(json.dumps(dict(build, mod="1", probes=1)))
        (root / "game.log").write_text((root / "game.log").read_text() +
            "Opening file: /test/ExperimentalSaves/trial/trial.timber\n"
            "wildfire_timberborn_compatibility_probe_result ok\n")
        control = shutil.copytree(root, root.parent / "control")
        (control / "copy/trial.timber").rename(control / "copy/control.timber")
        (control / "baseline").write_text("control")
        (control / "steam-build.json").write_text(json.dumps(dict(build, recorder="1")))
        lines = (root / "game.log").read_text().splitlines()
        (control / "game.log").write_text("\n".join(
            line.replace("trial", "control").replace("- Wildfire", "- Frame Recorder")
            for line in lines if not line.startswith("wildfire_")) + "\n")
        for dll in (control / "probe/Scripts").glob("Wildfire.*"):
            dll.unlink()
        return root.parent / "test.sqlite", control

    def test_index_aligns_control_to_saved_phase_and_keeps_incomplete_tail_out_of_windows(self):
        output, control = self.index_inputs()
        sweep_index.write(output, [self.folder], control, resumed=True)
        with closing(sqlite3.connect(output)) as db:
            self.assertEqual(db.execute("SELECT version, due FROM runs JOIN ticks USING(run) "
                                        "WHERE tick=1 ORDER BY run").fetchall(), [("1", 1), ("control", 1)])
            self.assertEqual(db.execute("SELECT count(*) FROM ticks").fetchone(), (576,))
            self.assertEqual(db.execute("SELECT count(*) FROM windows").fetchone(), (574,))
            self.assertEqual(db.execute("SELECT count(*),sum(slow_frames) FROM steady").fetchone(), (558, 558))
            self.assertEqual(db.execute("SELECT count(cpu_ms) FROM frames").fetchone(), (0,))
            self.assertEqual(db.execute("SELECT count(*) FROM presentation").fetchone(), (0,))
        with self.assertRaises(FileExistsError):
            sweep_index.write(output, [self.folder], control, resumed=True)

    def test_index_keeps_plain_callbacks_without_inventing_phase_costs(self):
        self.use_plain_speeds()
        frames = self.folder / "unity.tsv"
        frames.write_text(frames.read_text().replace("2 2 40000\n", "2 2 16000\n"))
        output, control = self.index_inputs()
        sweep_index.write(output, [self.folder], control, resumed=True)
        with closing(sqlite3.connect(output)) as db:
            for run in (1, 2):
                rows = db.execute("SELECT tick, speed, due, callback_ms FROM ticks WHERE run=? ORDER BY tick",
                                  (run,)).fetchall()
                self.assertEqual(rows, [(t, 1 + (t - 1) // 96, t % 5 in (1, 2, 4), 40) for t in range(1, 289)])
            self.assertEqual(db.execute("SELECT first_slow_offset FROM windows WHERE run=1 AND tick<=2 "
                                        "ORDER BY tick").fetchall(), [(None,), (0,)])
            self.assertEqual(db.execute("SELECT count(before_ms), count(buckets_ms), count(late_to_schedule_ms) "
                                        "FROM ticks").fetchone(), (0, 0, 0))

    def test_index_rejects_mixed_and_incomplete_phase_recordings(self):
        output, control = self.index_inputs()
        for name in ("tick-phases", "phases.tsv"):
            (control / name).unlink()
            with self.assertRaisesRegex(ValueError, "incomplete phase"):
                sweep_index.write(output, [self.folder], control, resumed=True)
            self.assertFalse(output.exists())

    def frame_tail_inputs(self):
        root = self.folder
        # Update runs 3 ms into each frame. The end callback runs 28 ms
        # into the same frame, before that frame's Present call.
        native = ["frequency\t1000"]
        timings = ["frequency 1000"]
        unity = ["1 0 40000"]
        phases = []
        for tick in range(289):
            start = tick * 40 + 1
            native.append(f"{tick+1}\t{start+3}\t{tick}\t{tick}\t1\t0")
            timings.append(f"{tick+1} {start} {start+30} 40 4 2 11")
            if tick:
                unity.append(f"{tick+1} {tick} 40000")
                frame = start - 40
                phases.append(f"{tick} {frame+4} {frame+5} {frame+19} 25 {tick} {frame+21} {frame+28}")
        for name, rows in (("native", native), ("unity", unity), ("phases", phases)):
            (root / (name + ".tsv")).write_text("\n".join(rows))

        return unity, timings

    def test_phase_only_report_and_index_reject_an_offset_last_tick(self):
        output, _ = self.index_inputs()
        frames, _ = self.frame_tail_inputs()
        report(self.folder)
        # The last tick closes the preceding window. It has its own end
        # callback but no complete Unity interval of its own.
        frames[-1] = "289 289 40000"
        (self.folder / "unity.tsv").write_text("\n".join(frames))
        with self.assertRaisesRegex(ValueError, "tick frame"):
            report(self.folder)
        with self.assertRaisesRegex(ValueError, "tick frame"):
            sweep_index.write(output, [self.folder], resumed=True)
        self.assertFalse(output.exists())

    def test_index_splits_cpu_frame_at_the_verified_end_callback(self):
        output, _ = self.index_inputs()
        root = self.folder
        unity, timings = self.frame_tail_inputs()
        (root / "presentation.tsv").write_text("\n".join(timings))
        marker = root / "presentation"
        marker.write_text("2")
        with self.assertRaisesRegex(ValueError, "presentation protocol"):
            sweep_index.write(output, [root], resumed=True)
        self.assertFalse(output.exists())
        marker.write_text("1")
        # Equally long frames can hide a one-frame disagreement between
        # the Unity tick and the singleton's end callback.
        shifted = [unity[0], *(f"{tick+1} {tick+1} 40000" for tick in range(1, 289))]
        (root / "unity.tsv").write_text("\n".join(shifted))
        with self.assertRaisesRegex(ValueError, "tick frame"):
            report(root)
        with self.assertRaisesRegex(ValueError, "tick frame"):
            sweep_index.write(output, [root], resumed=True)
        self.assertFalse(output.exists())
        (root / "unity.tsv").write_text("\n".join(unity))
        sweep_index.write(output, [root], resumed=True)
        with closing(sqlite3.connect(output)) as db:
            self.assertEqual(db.execute("SELECT count(*),min(tick),max(tick) FROM presentation").fetchone(),
                             (283, 3, 287))
            self.assertEqual(db.execute("SELECT to_end_ms,after_end_ms,wait_ms,gpu_ms,present_gap_ms "
                                        "FROM presentation WHERE tick=3").fetchone(), (28, 12, 4, 11, 40))

    def test_index_preserves_between_tick_collection_and_late_unity_gap(self):
        output, _ = self.index_inputs()
        # A collection between the final two native ticks. Only the
        # second Unity interval in tick 287's window exceeds 25 ms.
        for name, lines in (
                ("native", ["288\t11510\t287\t287\t1\t1", "289\t11520\t288\t288\t1\t1"]),
                ("unity", ["288 287 16000", "289 289 40000"]),
                ("phases", ["288 11510 11511 11511 8"])):
            path = self.folder / (name + ".tsv")
            path.write_text("\n".join(path.read_text().splitlines()[:-1] + lines))
        log = self.folder / "game.log"
        log.write_text(log.read_text().replace("frames=289", "frames=290"))
        sweep_index.write(output, [self.folder], resumed=True)
        with closing(sqlite3.connect(output)) as db:
            self.assertEqual(db.execute("SELECT from_tick,to_tick,gap_ms FROM collections").fetchall(),
                             [(287, 287, 30)])
            self.assertEqual(db.execute("SELECT tick_ms,peak_ms,first_slow_offset FROM windows WHERE tick=287")
                             .fetchone(), (16, 40, 1))

    def test_index_refuses_mixed_inputs_before_writing(self):
        output, control = self.index_inputs()
        for file, before, after, reason in [
                ("population.tsv", "145\t10", "145\t11", "population"),
                ("game.log", "origin=300", "origin=301", "schedule"),
                ("game.log", "start screen", "start other", "display"),
                ("local-source", self.seal, "e"*64, "sources")]:
            path = control / file
            original = path.read_text()
            with self.subTest(file=file, change=after):
                path.write_text(original.replace(before, after))
                with self.assertRaisesRegex(ValueError, reason):
                    sweep_index.write(output, [self.folder], control, resumed=True)
                self.assertFalse(output.exists())
                path.write_text(original)
