from unittest import TestCase

from runoff import AREA, CELLS, POOLS, check_ash, water


class RunoffTest(TestCase):
    def measure(self, first=.06, neighbor=.02, separate=.12, below=0):
        # Each half-tile of water only contains half its concentration in volume.
        columns = ["0"] * (2 * AREA)
        for i, concentration in zip(POOLS, (first, neighbor, separate)):
            columns[i] = f"1:{below}:0:2:1"
            columns[AREA + i] = f".5:{concentration}:0:14:.5"
        return water({"WaterMapNew": {"WaterColumns": {"Array": " ".join(columns)}}}, 6)

    def test_flow_between_neighbors_keeps_both_doses_in_their_own_pools(self):
        self.assertEqual(self.measure(first=.04, neighbor=.04), [.02, .02, .06])
        with self.assertRaisesRegex(ValueError, "connected pool"):
            self.measure(first=.04, separate=.14)
        with self.assertRaisesRegex(ValueError, "No flow"):
            self.measure(first=.08, neighbor=0)
        with self.assertRaisesRegex(ValueError, "separate pool"):
            self.measure(separate=.24)
        with self.assertRaisesRegex(ValueError, "underground"):
            self.measure(below=.02)

    def test_last_deposit_must_be_unique_and_loose(self):
        last = CELLS[2]
        air = [0] * (last + 1)
        air[last] = (3 << 9) | (7 << 12)
        row = f"ASH\t{last}\t3\t3\t0\t552\t554\t2\t216\t216"
        self.assertEqual(check_ash(row, air, 3), [(last, 3, 3, 0, 552, 554, 2, 216, 216)])
        with self.assertRaisesRegex(ValueError, "ledger"):
            check_ash(row + "\n" + row, air, 3)
        with self.assertRaisesRegex(ValueError, "ledger"):
            check_ash(row.replace("\t0\t", "\t7\t"), air, 3)

    def test_no_residual_ash_outside_the_pools(self):
        # Other transport fields can remain after the final debit.
        check_ash("", [1, 1 << 15], 6)
        for extra in (1 << 9, 7 << 12):
            with self.subTest(word=extra), self.assertRaisesRegex(ValueError, "packed ash"):
                check_ash("", [extra], 6)
