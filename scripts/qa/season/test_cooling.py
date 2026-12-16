import struct
import unittest
from types import SimpleNamespace

from cooling import FOLKTAILS, check_clock, decode, summarize


def row(tick, index=-1, cell=0, air=0):
    return struct.pack("<IiHI", tick, index, cell, air)


class CoolingTests(unittest.TestCase):
    def test_empty_steps_and_spent_flames(self):
        data = (row(31) + row(31, 9, 0x2070) + row(31, 10, 0x4001) +
                row(31, 11, 0, 3 << 3 | 2 << 9) + row(32))
        steps = decode(data)
        self.assertEqual(summarize(steps[31]), dict(fire=1, flash=1, heat=1, peak=7, smoke=1, ash=1))
        self.assertEqual(steps[32], {})

    def test_reject_silent_overwrites_and_cross_step_rows(self):
        cell = row(31, 11, 0x10)
        for data in [cell, row(31)*2, row(31)+cell*2, row(32)+cell, row(31)+row(31, 9, 15)]:
            with self.subTest(data=data), self.assertRaises(ValueError):
                decode(data)

    def test_native_reload_rounding_cannot_mask_lost_fire_time(self):
        start = SimpleNamespace(day=1, time=1534, seed=FOLKTAILS, tick=39, phase=6_000_000)
        opened = SimpleNamespace(**vars(start))
        opened.time -= 1
        end = SimpleNamespace(time=1536, seed=FOLKTAILS, tick=41, phase=4_000_000)
        observed = [(1, 40), (3, 41)]
        check_clock(start, opened, end, observed)
        with self.assertRaisesRegex(ValueError, "dispatch"):
            check_clock(start, opened, end, [(1, 40), (2, 41)])
        opened.phase = 0
        with self.assertRaisesRegex(ValueError, "fire time"):
            check_clock(start, opened, end, observed)
