import hashlib
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from compare import audit_trial, paired_conditions
from recording import check_session, check_steam_pair, check_timing_events, verify_control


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

    def trial(self, log=None, **changes):
        (self.folder / "steam-build.json").write_text(json.dumps({**self.receipt, **changes}))
        (self.folder / "game.log").write_text(log or self.log)
        with patch("recording.check_archive"):  # No native installation in this fixture.
            return audit_trial(self.folder, "control", 1, local_source=(self.folder / "local-source").read_text(), sweep=True)

    graphics = ("Initializing Metal device caps: Apple M2 Pro\n"
                "Display resolution: 1920 x 1080\nFull screen: True\n"
                "Resolution scale: 1\nVSync count: 1\nFrame rate limit: \n")

    def test_same_screen_and_vsync_can_hide_different_rendering_loads(self):
        control = self.trial(self.graphics + self.log)
        same = self.trial(self.graphics + self.log + "Resolution scale: 0.75\n")
        result = paired_conditions(control, same, 1)
        self.assertEqual(result["display"], "1920x1080 vsync=1")
        self.assertEqual(result["graphics"]["scale"], "1")
        self.assertEqual(result["graphics"]["frameLimit"], "")
        for old, new in (("scale: 1", "scale: 0.75"), ("True", "False"), ("limit: ", "limit: 30"),
                         ("M2 Pro", "M1"), ("1920 x 1080", "2880 x 1800"), ("count: 1", "count: 0")):
            changed = self.trial(self.graphics.replace(old, new) + self.log)
            with self.subTest(setting=old), self.assertRaisesRegex(ValueError, "Different graphics"):
                paired_conditions(control, changed, 1)
        with self.assertRaisesRegex(ValueError, "Different graphics"):
            paired_conditions(control, self.trial(), 1)

    def test_runtime_render_scale_can_differ_despite_identical_launch_settings(self):
        def recorded(scale):
            return self.trial(self.graphics + self.log.replace("vsync=1", f"vsync=1 renderScale={scale}"))

        half = recorded("0.5")
        matched = paired_conditions(half, recorded("0.5"), 1)
        self.assertEqual(matched["display"], "1920x1080 vsync=1 renderScale=0.5")
        for other in (recorded("1"), self.trial(self.graphics + self.log)):
            with self.assertRaisesRegex(ValueError, "Unmatched game build or display"):
                paired_conditions(half, other, 1)

    def test_runtime_cap_distinguishes_identical_launch_settings_with_vsync_off(self):
        # The game logged its launch settings before the recorder warmed up.
        log = self.log.replace("vsync=1", "vsync=0")
        for launch in (self.graphics, ""):
            recording = launch + "CAP target=60\n" + log
            capped = self.trial(recording)
            same = paired_conditions(capped, self.trial(recording), 1)
            self.assertEqual(same["graphics"]["targetFrameRate"], "60")
            for marker in ("CAP target=-1\n", "CAP target=30\n", ""):
                with self.subTest(marker=marker), self.assertRaisesRegex(ValueError, "Different graphics"):
                    paired_conditions(capped, self.trial(launch + marker + log), 1)

    def test_runtime_cap_requires_one_reading_before_sampling(self):
        with self.assertRaisesRegex(ValueError, "Incomplete graphics"):
            self.trial("Resolution scale: 1\nCAP target=60\n" + self.log)
        for marker in ("CAP target=60\nCAP target=30\n", "CAP target=fast\n"):
            with self.assertRaisesRegex(ValueError, "frame target"):
                self.trial(self.graphics + marker + self.log)
        with self.assertRaisesRegex(ValueError, "frame target"):
            self.trial(self.log.replace("BASELINE complete", "CAP target=60\nBASELINE complete"))

    def test_native_settings_must_be_complete_and_stable_during_capture(self):
        with self.assertRaisesRegex(ValueError, "Incomplete graphics"):
            self.trial(self.graphics.replace("Resolution scale: 1\n", "") + self.log)
        with self.assertRaisesRegex(ValueError, "Missing Resolution scale"):
            self.trial(self.graphics.replace("scale: 1", "scale: ") + self.log)
        log = self.graphics + self.log
        self.trial("Resolution scale: 0.5\n" + log)
        self.trial(log.replace("BASELINE complete", self.graphics + "BASELINE complete"))
        with self.assertRaisesRegex(ValueError, "changed during"):
            self.trial(log.replace("BASELINE complete", "Resolution scale: 0.5\nBASELINE complete"))

    def test_pinned_recorder_must_match_the_launch_and_actual_save(self):
        self.assertEqual(self.trial().rows[-1].last, 1)
        for change in (dict(branch="public"), dict(recorder="0.1.0.1"), dict(version="1.1.2.8"),
                       dict(managedSha256="incomplete"), dict(managedCount=True),
                       dict(log=self.log.replace("trial.timber", "other.timber"))):
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.trial(**change)

    def test_wildfire_must_match_its_mod_and_compatibility_results(self):
        log = self.log.replace("Frame Recorder", "Wildfire") + "wildfire_timberborn_compatibility_probe_result probe=test\n"
        info = self.receipt.copy()
        info.update(mod=info.pop("recorder"), probes=1)
        path = self.folder / "steam-build.json"
        path.write_text(json.dumps(info))
        check_session(self.folder, "wildfire", log)
        for change in (dict(mod="0.1.0.1"), dict(probes=2), dict(probes=True)):
            path.write_text(json.dumps({**info, **change}))
            with self.subTest(change=change), self.assertRaises(ValueError):
                check_session(self.folder, "wildfire", log)

    def test_calibration_and_startup_compare_two_recordings_of_the_same_kind(self):
        other = self.folder.parent / "other"
        other.mkdir()
        for role in ("control", "wildfire"):
            receipt = self.receipt.copy()
            if role == "wildfire":
                receipt.update(mod=receipt.pop("recorder"), probes=10)
            for folder in (self.folder, other):
                (folder / "steam-build.json").write_text(json.dumps(receipt))
            check_steam_pair(self.folder, other, roles=(role, role))
            with self.assertRaisesRegex(ValueError, "roles"):
                check_steam_pair(self.folder, other)
            (other / "steam-build.json").write_text(json.dumps(dict(receipt, build="124")))
            with self.assertRaisesRegex(ValueError, "Different Steam"):
                check_steam_pair(self.folder, other, roles=(role, role))

    def test_only_one_exact_completion_can_close_the_recording(self):
        for log in (self.log.replace("frames=2", "frames=20"), self.log + "BASELINE complete ticks=1 frames=2\n",
                    self.log + "BASELINE start 1920x1080 vsync=1\n"):
            with self.subTest(log=log), self.assertRaises(ValueError):
                self.trial(log)

    def test_audit_events_invalidate_timings_even_if_marker_files_were_lost(self):
        for event in ("settled_observation", "settled_plan", "population", "field_rest", "field_material",
                      "field_wetness", "field_updates", "burn_material"):
            with self.subTest(event=event), self.assertRaisesRegex(ValueError, "audit"):
                check_timing_events(self.log + f"wildfire_{event}_verified tick=1\n", sweep=False)

    def test_speed_sweep_excludes_detailed_step_timing(self):
        for event in ("owned_runtime_profile", "timberborn_step_profile", "stage_cost"):
            log = self.log + f"wildfire_{event} tick=1\n"
            check_timing_events(log, sweep=False)
            with self.subTest(event=event), self.assertRaisesRegex(ValueError, "profiling"):
                check_timing_events(log, sweep=True)
        (self.folder / "local-trace").touch()
        with self.assertRaisesRegex(ValueError, "profiling"):
            self.trial()

    def test_speed_marker_must_match_the_segment_length(self):
        (self.folder / "speed-sweep").write_text("32")
        with self.assertRaises(ValueError):
            self.trial()


class ArchiveTests(unittest.TestCase):
    def test_steam_pair_requires_matching_depot_and_assemblies_if_either_run_is_pinned(self):
        with TemporaryDirectory() as directory:
            control, wildfire = (Path(directory) / role for role in ("control", "wildfire"))
            control.mkdir()
            wildfire.mkdir()
            check_steam_pair(control, wildfire)
            common = dict(branch="experimental", build="123", manifest="234",
                          managedSha256="a"*64, managedCount=345, version="1.1.2.9")
            (control / "steam-build.json").write_text(json.dumps(dict(common, recorder="0.1.0.0")))
            with self.assertRaises(ValueError):
                check_steam_pair(control, wildfire)
            treatment = dict(common, mod="0.1.0.127", probes=10)
            target = wildfire / "steam-build.json"
            target.write_text(json.dumps(treatment))
            check_steam_pair(control, wildfire)
            for change in (dict(branch="public"), dict(build="124"), dict(manifest="235"),
                           dict(managedSha256="b"*64), dict(managedCount=344), dict(version="1.0"),
                           dict(recorder="0.1.0.0")):
                target.write_text(json.dumps({**treatment, **change}))
                with self.subTest(change=change), self.assertRaises(ValueError):
                    check_steam_pair(control, wildfire)

    def test_control_accepts_empty_roots_but_no_other_content(self):
        with TemporaryDirectory() as directory:
            probe = Path(directory)
            (probe / "Scripts").mkdir()
            (probe / "manifest.json").touch()
            (probe / "Scripts/FrameRecorder.dll").touch()
            extra = probe / "Goods/Water"
            extra.mkdir(parents=True)
            verify_control(probe)
            file = extra / "water.json"
            file.touch()
            with self.assertRaisesRegex(ValueError, "only the recorder"):
                verify_control(probe)
            file.unlink()
            file.symlink_to(probe / "Scripts")
            with self.assertRaisesRegex(ValueError, "No links"):
                verify_control(probe)
