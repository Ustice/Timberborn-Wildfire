from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

from wetness import LAST, compare_live, measure


class WetnessTests(unittest.TestCase):
    def trial(self, case, hits, cells, excluded=()):
        with TemporaryDirectory() as folder, redirect_stdout(StringIO()), patch("wetness.frames", return_value=cells):
            (Path(folder)/f"{case}.hits").write_text(hits)
            measure(case, Path(folder), cells[0], {1: 0, 2: 0}, excluded)

    def test_only_heat_sweep_allows_later_settlement_fuel_changes(self):
        with TemporaryDirectory() as folder, redirect_stdout(StringIO()), patch("wetness.apply_frame"):
            root = Path(folder)
            (root/"fire-cells.bin").touch()
            with patch("wetness.frames", return_value=[[0]] * (LAST+1) + [[1]]):
                self.assertEqual(set(), compare_live(root, root, full_fire_check=False))
                with self.assertRaisesRegex(ValueError, "Fuel or flame"):
                    compare_live(root, root)
            with patch("wetness.frames", return_value=[[0]] * LAST + [[8192]]):
                with self.assertRaisesRegex(ValueError, "Fuel or flame"):
                    compare_live(root, root, full_fire_check=False)

    def test_same_target_can_go_cold_before_second_bucket(self):
        cells = [[8193], [2049], [1025]]
        self.trial("cool-2", "1 0\n", cells)
        with self.assertRaises(ValueError):
            self.trial("cool-2", "1 0\n2 0\n", cells)
        with self.assertRaises(ValueError):
            self.trial("recorded", "1 0\n", cells)

    def test_rejects_missing_water_or_hot_unmatched_site(self):
        with self.assertRaises(ValueError):
            self.trial("cool-2", "1 0\n", [[8193], [1], [1]])
        with self.assertRaises(ValueError):
            self.trial("dry", "", [[8193], [1], [1]], [0])

    def test_recorded_pours_need_two_burning_targets_in_sequence(self):
        self.trial("recorded", "1 0\n2 0\n", [[8193], [10241], [2049]])
