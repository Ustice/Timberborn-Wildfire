from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase

from mist_cleanup import Fallout, check_challenge, check_cleanup, check_path


class MistCleanupTest(TestCase):
    start = Fallout((3,) * 6, 34, 6, 1)
    paused = Fallout((3,) * 6, 34, 6, 0, 1)
    swept = Fallout((0, 0, 3, 3, 3, 3), 23, 17, 1)
    end = Fallout((2, 2, 3, 3, 3, 3), 26, 18, 1)

    def test_road_ash_is_already_in_the_field_total_and_cargo_counts_once(self):
        check_cleanup(self.start, self.swept, False)
        check_cleanup(self.start, self.paused, True)
        with self.assertRaisesRegex(ValueError, "interrupted delivery"):
            check_cleanup(self.start, self.start._replace(stored=7, carried=0), True)
        for lost in (self.swept._replace(carried=0), self.swept._replace(stored=18)):
            with self.assertRaisesRegex(ValueError, "Lost or duplicated"):
                check_cleanup(self.start, lost, False)
        with self.assertRaisesRegex(ValueError, "No road cleanup"):
            check_cleanup(self.start, self.swept._replace(piles=self.start.piles), False)

    def readings(self, paused=False):
        rows = [dict(sample=i, completed=i, revision=i, present="True", water=1, state=0,
                     sources="6" if i == 61 else "0", smoke={61: "18", 62: "12"}.get(i, "0"),
                     ash=18) for i in range(71)]
        if not paused:
            for i in range(60, 71):
                rows[i].update(water=int(i < 63), state={63: 10917, 64: 6821}.get(i, 0),
                               ash=12 if i == 60 else 14 if i < 63 else 16)
        return rows

    def test_only_a_cleared_path_spends_droplets_after_natural_fallout(self):
        rows = self.readings()
        check_challenge(rows, self.swept, self.end, False)
        for i, edit in [(10, dict(water=0)), (61, dict(ash=16)), (63, dict(state=10902)),
                        (64, dict(state=0)), (65, dict(state=4096)), (66, dict(water=1)), (67, dict(completed=66))]:
            with self.subTest(i=i), self.assertRaises(ValueError):
                check_challenge(rows[:i] + [rows[i] | edit] + rows[i+1:], self.swept, self.end, False)
        for bad in (self.end._replace(piles=(3, 2, 2, 3, 3, 3)), self.end._replace(stored=17)):
            with self.assertRaisesRegex(ValueError, "Fresh fallout"):
                check_challenge(rows, self.swept, bad, False)

    def test_clogged_control_keeps_water_and_cannot_gain_a_free_cloud(self):
        rows = self.readings(paused=True)
        check_challenge(rows, self.paused, self.paused, True)
        rows[63]["state"] = 4096
        with self.assertRaisesRegex(ValueError, "droplets"):
            check_challenge(rows, self.paused, self.paused, True)

    def test_selected_path_tracks_the_three_saved_piles(self):
        log = "MIST path=5 ash=3 visible=True\nMIST path=58 ash=0 visible=False\nMIST path=69 ash=2 visible=True"
        saves = (self.start, self.swept, self.end)
        with TemporaryDirectory() as root:
            folder = Path(root)
            build = folder / "steam-build.json"
            build.write_text('{"mod":"0.1.0.139"}')
            check_path(folder, "", saves)
            build.write_text('{"mod":"0.1.0.140"}')
            with self.assertRaisesRegex(ValueError, "capture"):
                check_path(folder, log, saves)
            for i in (5, 58, 69):
                (folder / f"path-{i}.png").write_bytes(b"\x89PNG\r\n\x1a\n")
            check_path(folder, log, saves)
            for bad in ("", log.replace("False", "True"), log.replace("ash=2", "ash=1")):
                with self.assertRaisesRegex(ValueError, "visibility"):
                    check_path(folder, bad, saves)
            (folder / "path-58.png").write_bytes(b"")
            with self.assertRaisesRegex(ValueError, "Invalid path capture"):
                check_path(folder, log, saves)
