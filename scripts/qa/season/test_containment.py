import unittest
from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

from containment import hot_frames, summarize


class ContainmentTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)

    def test_each_hot_site_belongs_to_exactly_one_step_record(self):
        path = self.root / "hot.txt"
        path.write_text("1 5:8192 8:16\n2\n")
        self.assertEqual(list(hot_frames(path, 2)), [(1, {5: 8192, 8: 16}), (2, {})])
        for text in ("1\n", "1 5:8192 5:16\n2\n", "1 5:15\n2\n", "1\n3\n"):
            path.write_text(text)
            with self.subTest(text=text), self.assertRaises(ValueError):
                list(hot_frames(path, 2))

    def test_do_not_count_reference_seed_or_drop_missing_doses(self):
        header = "seed,case,applied,firstSpread,peak,lastFlame,flameSteps,remaining,spent,reached\n"
        row = "13,1,0,1,12,12,0,5,1\n"
        trial = (None, 42, 60, {"13": [(13, 11184)]})
        path = self.root / "results.csv"
        with patch("containment.seeds", return_value=[7]), patch("containment.COUNT", 1), redirect_stdout(StringIO()) as log:
            path.write_text(header + "42," + row + "7," + row)
            summarize(self.root, "pine", trial)
            self.assertIn("13 of 1 no spread 1 out 1", log.getvalue())
            for bad in ("", "42," + row, "7," + row.replace("13,1,", "13,0,")):
                path.write_text(header + "42," + row + bad)
                with self.subTest(bad=bad), self.assertRaises(ValueError):
                    summarize(self.root, "pine", trial)
