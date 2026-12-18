import unittest

from frame_windows import measure, summary


class FrameWindowsTests(unittest.TestCase):
    def setUp(self):
        self.trace = "frequency\t1000\n" + "\n".join(
            f"{i+20}\t{stamp}\t{(i+1)//2}\t{(i+1)//2}\t1\t0"
            for i, stamp in enumerate([0, 25, 32, 48, 64, 80]))
        self.frames = "20 0 10000\n21 20 16000\n22 20 16000\n23 22 33000\n24 22 16000\n25 24 16000"

    def test_separates_callback_skew_from_engine_frames_and_omits_incomplete_tick(self):
        rows = measure(self.trace, self.frames, 3)
        self.assertEqual([w.tick for w in rows], [1, 2])
        self.assertEqual(rows[0].callbacks, (25, 7))
        self.assertEqual(rows[0].frames, (16, 16))
        self.assertFalse(rows[0].due)
        self.assertTrue(rows[1].due)
        self.assertEqual(summary(rows[1:])["unity"]["over25"], 1)
        self.assertEqual(summary(rows[1:])["callbacks"]["over25"], 0)

    def test_tick_before_callback_uses_following_delta(self):
        frames = self.frames.replace(" 20 ", " 21 ").replace(" 22 ", " 23 ").replace(" 24 ", " 25 ")
        rows = measure(self.trace, frames, 3)
        self.assertEqual(rows[0].frames, (16, 33))
        self.assertEqual(rows[1].frames, (16, 16))

    def test_rejects_shifted_ticks_invalid_deltas_and_incomplete_recordings(self):
        for bad in ("19 20 16000", "21 22 16000", "21 20 0", "21 18 16000", ""):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                measure(self.trace, self.frames.replace("21 20 16000\n", bad + "\n" if bad else ""), 3)
