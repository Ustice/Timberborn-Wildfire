from unittest import TestCase

from runoff import AREA, CELLS, POOLS, check_ash, compare_water, water


class RunoffTest(TestCase):
    def measure(self, first=.06, neighbor=.02, separate=.12, below=0, lower_depth=1, depth=.5, overflow=0):
        # Each half-tile of water only contains half its concentration in volume.
        columns = ["0"] * (2 * AREA)
        for i, concentration in zip(POOLS, (first, neighbor, separate)):
            columns[i] = f"{lower_depth}:{below}:0:2:1"
            columns[AREA + i] = f"{depth}:{concentration}:{overflow}:14:.5"
        return water({"WaterMapNew": {"WaterColumns": {"Array": " ".join(columns)}}}, 6)

    def test_flow_between_neighbors_keeps_both_doses_in_their_own_pools(self):
        columns = self.measure(first=.04, neighbor=.04)
        self.assertEqual([c.pollution for c in columns], [0, 0, 0, .02, .02, .06])
        with self.assertRaisesRegex(ValueError, "connected pool"):
            self.measure(first=.04, separate=.14)
        with self.assertRaisesRegex(ValueError, "No flow"):
            self.measure(first=.08, neighbor=0)
        with self.assertRaisesRegex(ValueError, "separate pool"):
            self.measure(separate=.24)
        with self.assertRaisesRegex(ValueError, "underground"):
            self.measure(below=.02)

    def test_equal_pollution_can_hide_changed_water_on_reload(self):
        before = self.measure()
        for changed in (self.measure(lower_depth=2),
                        self.measure(depth=1, first=.03, neighbor=.01, separate=.06),
                        self.measure(depth=.375, overflow=.125)):
            with self.subTest(changed=changed):
                self.assertNotEqual(before, changed)
                with self.assertRaisesRegex(ValueError, "Changed water"):
                    compare_water(before, changed)

    def test_only_advancing_water_can_differ_by_rounding(self):
        before = self.measure()
        after = self.measure(lower_depth=1.000001, first=.06000002)
        self.assertNotEqual(before, after)
        compare_water(before, after)

    def test_rejects_invalid_water_even_when_pollution_totals_pass(self):
        for changes in (dict(below=-.25), dict(depth=.625, overflow=-.125)):
            with self.subTest(changes=changes), self.assertRaisesRegex(ValueError, "Invalid native column"):
                self.measure(**changes)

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
