import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace

from runoff import check_rinse, check_receipt, check_runoff


DRY = ("BURN water step=100 automatic_washout=registered attempts=101 "
       "prepared=0 removed=0 taint_volume=0\n")
FINAL = "BURN automatic_washout=registered attempts=121 prepared=2 removed=4 taint_volume="
WARNING = ("wildfire_timberborn_player_fire_alert_focus_ready cell_index=21022\n"
           "wildfire_timberborn_ash_runoff_warning cell_index=21022\n")


class RunoffTests(unittest.TestCase):
    def test_delayed_pine_keeps_smoke_and_ash_quantities_separate_from_pollution(self):
        def sample(tick, smoke, ash, contaminated_smoke=0, contaminated_ash=0):
            return SimpleNamespace(tick=tick, smoke=smoke, tainted_smoke=contaminated_smoke,
                                   ash=lambda: ash, tainted_ash=contaminated_ash, water_peak=0,
                                   soil=bool(ash and contaminated_ash))

        with TemporaryDirectory() as directory:
            folder = Path(directory)
            shader = folder / "probe/ComputeShaders/wildfire_compute_mac"
            shader.parent.mkdir(parents=True)
            shader.write_bytes(b"current")
            (folder / "tree-layers").touch()
            log = "BURN automatic_washout=registered attempts=121 prepared=0 removed=0 taint_volume=0"
            start = sample(1887, 0, 0)
            start.order = "pine/21023/1/0/0.4/5"
            for profile, wisp, air, deposit, residual in [("", 0, 0, 0, 0), ("whole", 1, 16, 49, 63)]:
                first = sample(1893, 1, 0, wisp)
                first.cells = {21023: 0x9328}
                middle = sample(1945, 85, 63, air, deposit)
                end = sample(2007, 8, 67, 0, residual)
                check_runoff(folder, log, profile, start, first, middle, end)
                for point, attr in [(first, "tainted_smoke"), (middle, "tainted_smoke"), (middle, "tainted_ash"),
                                    (end, "tainted_smoke"), (end, "tainted_ash")]:
                    before = getattr(point, attr)
                    setattr(point, attr, 0 if before else 1)
                    with self.subTest(profile=profile, tick=point.tick, attr=attr), self.assertRaises(ValueError):
                        check_runoff(folder, log, profile, start, first, middle, end)
                    setattr(point, attr, before)

    def test_shallow_column_allows_saturation_but_not_missing_or_excess_dose(self):
        check_receipt(WARNING + FINAL + "0.075", 4, 4, shallow=True)
        for dose in ("0", "nan", ".081"):
            with self.subTest(dose=dose), self.assertRaisesRegex(ValueError, "dose"):
                check_receipt(WARNING + FINAL + dose, 4, 4, shallow=True)

    def test_clean_ash_cannot_pollute_or_warn(self):
        check_receipt(FINAL + "0", 4, 0, shallow=True)
        for log in (WARNING + FINAL + "0", FINAL + ".02"):
            with self.assertRaises(ValueError):
                check_receipt(log, 4, 0, shallow=True)

    def test_counts_and_alert_location_must_agree(self):
        log = WARNING + FINAL + ".08"
        for invalid in (log.replace("prepared=2", "prepared=1"), log.replace("removed=4", "removed=3"),
                        log.replace("21022", "210221", 1), WARNING + log, log + "\n" + FINAL + ".08"):
            with self.assertRaises(ValueError):
                check_receipt(invalid, 4, 4, shallow=True)

    def test_positive_receipt_requires_native_water_and_saved_cursor(self):
        before = SimpleNamespace(root_column="0", washout=None, burning=False, ash=lambda: 45)
        sample = SimpleNamespace(ash=lambda: 41, tainted_ash=41, burning=False, smoke=0, tick=1989,
                                 water_peak=0, washout={"LastCell": 21022, "LastDoseTick": 1989})
        log = DRY + WARNING + FINAL + ".078"
        with self.assertRaisesRegex(ValueError, "Water contamination"):
            check_rinse(log, "whole", before, [sample])
        sample.water_peak = .17
        check_rinse(log, "whole", before, [sample])
        sample.washout = None
        with self.assertRaisesRegex(ValueError, "cursor"):
            check_rinse(log, "whole", before, [sample])
