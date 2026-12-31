import json
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

from check import digest
from midgame import check_branches
from player_receipt import adapter_run, check_package, compare_adapters


def trial(root, branch):
    folder = root / branch
    probe = folder / "probe"
    (probe / "Scripts").mkdir(parents=True)
    (folder / "completed-lock").mkdir()
    (folder / "stock-watch").touch()
    (folder / "completed-lock/lock.json").write_text(json.dumps({"branch": branch}))
    (folder / "steam-build.json").write_text(json.dumps(dict(
        branch=branch, build="1", manifest="2", version="3", mod="4")))
    (probe / "manifest.json").write_text('{"Version":"4"}')
    for dll in ("Wildfire.Core", "Wildfire.Timberborn"):
        (probe / "Scripts" / (dll + ".dll")).write_text(dll)
    seal(folder)
    (probe / "Scripts/SeasonObserver.dll").touch()
    saves = "Saves" if branch == "public" else "ExperimentalSaves"
    (folder / "game.log").write_text(f"Starting game version 3\nModded: true\n- Wildfire (v4)\n"
                                     f"Opening file: /test/{saves}/{branch}/{branch}.timber\n")
    return folder


def seal(folder):
    probe = folder / "probe"
    files = {f.relative_to(probe).as_posix(): digest(f) for f in probe.rglob("*")
             if f.is_file() and f.name != "SeasonObserver.dll"}
    (folder / "player-package.json").write_text(json.dumps(files))


class BranchTests(unittest.TestCase):
    def test_receipt_requires_checked_assemblies_and_all_remaining_files(self):
        with TemporaryDirectory() as directory:
            folder = trial(Path(directory), "experimental")
            files = json.loads((folder / "player-package.json").read_text())
            adapter = "Scripts/Wildfire.Timberborn.dll"
            (folder / "probe" / adapter).unlink()
            (folder / "recorded-assemblies.json").touch()
            missing = {"Wildfire.Timberborn.dll": files[adapter]}
            with patch("player_receipt.check_archive", return_value=missing) as verify:
                self.assertEqual(check_package(folder, "SeasonObserver"), files)
                verify.assert_called_once_with(folder)
                missing["Wildfire.Timberborn.dll"] = "0" * 64
                with self.assertRaisesRegex(ValueError, "local package"):
                    check_package(folder, "SeasonObserver")
                missing["Wildfire.Timberborn.dll"] = files[adapter]
                (folder / "probe/Scripts/Wildfire.Core.dll").unlink()
                with self.assertRaisesRegex(ValueError, "local package"):
                    check_package(folder, "SeasonObserver")
                missing["Wildfire.Core.dll"] = files["Scripts/Wildfire.Core.dll"]
                (folder / "probe/Scripts/SeasonObserver.dll").unlink()
                missing["SeasonObserver.dll"] = "1" * 64
                self.assertEqual(check_package(folder, "SeasonObserver"), files)
                self.assertEqual(digest(folder / "probe" / adapter), files[adapter])
                (folder / "probe/manifest.json").unlink()
                with self.assertRaisesRegex(ValueError, "local package"):
                    check_package(folder, "SeasonObserver")

    def test_adapter_comparison_needs_a_changed_adapter_and_unchanged_core(self):
        with TemporaryDirectory() as directory:
            folder = trial(Path(directory), "experimental")
            (folder / "copy").mkdir()
            (folder / "copy/experimental.timber").write_bytes(b"starting save")
            log = (folder / "game.log").read_text()

            def run(adapter, core="original"):
                files = {"Scripts/Wildfire.Timberborn.dll": adapter, "Scripts/Wildfire.Core.dll": core}
                return adapter_run(folder, log, files, {})

            before = run("first")
            compare_adapters(before, run("second"))
            with self.assertRaisesRegex(ValueError, "same adapter"):
                compare_adapters(before, run("first"))
            with self.assertRaisesRegex(ValueError, "outside the adapter"):
                compare_adapters(before, run("second", "changed"))


    def test_same_version_needs_both_save_roots_and_real_branch_receipts(self):
        with TemporaryDirectory() as directory:
            stable = trial(Path(directory), "public")
            experimental = trial(Path(directory), "experimental")
            check_branches(stable, experimental)
            with self.assertRaisesRegex(ValueError, "Wrong Steam"):
                check_branches(stable, stable)
            log = experimental / "game.log"
            log.write_text(log.read_text().replace("ExperimentalSaves", "Saves"))
            with self.assertRaisesRegex(ValueError, "Save folder"):
                check_branches(stable, experimental)

    def test_branches_may_have_different_game_binaries_but_need_complete_fingerprints(self):
        with TemporaryDirectory() as directory:
            stable = trial(Path(directory), "public")
            experimental = trial(Path(directory), "experimental")
            for trial_folder, key in [(stable, "a"), (experimental, "b")]:
                path = trial_folder / "steam-build.json"
                info = json.loads(path.read_text())
                info.update(managedCount=1, managedSha256=key * 64)
                path.write_text(json.dumps(info))
            check_branches(stable, experimental)
            del info["managedSha256"]
            path.write_text(json.dumps(info))
            with self.assertRaisesRegex(ValueError, "Incomplete managed"):
                check_branches(stable, experimental)

    def test_different_mod_sets_and_rebuilt_dlls_do_not_compare(self):
        with TemporaryDirectory() as directory:
            stable = trial(Path(directory), "public")
            experimental = trial(Path(directory), "experimental")
            log = stable / "game.log"
            original = log.read_text()
            log.write_text(original.replace("Modded: true", "Modded: true\n- Extra (v4)"))
            with self.assertRaisesRegex(ValueError, "mod order"):
                check_branches(stable, experimental)
            log.write_text(original)
            (stable / "probe/Scripts/Wildfire.Core.dll").write_text("replaced")
            seal(stable)
            with self.assertRaisesRegex(ValueError, "player package"):
                check_branches(stable, experimental)
