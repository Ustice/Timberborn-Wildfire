import struct
import unittest

from tank import pulse


class TankTrial(unittest.TestCase):
    def test_exact_single_debit(self):
        origin = 150936

        def heat(delta, amount):
            return struct.pack("<iBBB14x", origin + delta, 0, 1, amount)

        neighbors = b"".join(heat(d, 1) for d in (128, -128, 1, -1, 16384))
        paid = neighbors + heat(0, 2)
        pulse(paid, origin)
        for bad in (neighbors, neighbors + heat(0, 3), paid + paid, paid[:-1],
                    paid.replace(heat(1, 1), heat(-1, 1))):
            with self.assertRaises(ValueError):
                pulse(bad, origin)
