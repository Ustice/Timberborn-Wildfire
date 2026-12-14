import unittest

from badtide import contact_pairs, coverage, tile_summary


class CoverageTests(unittest.TestCase):
    def test_depth_splits_by_height_before_map_projection(self):
        # Two columns at x0 separated by an air gap. Above-water fuel stays dry.
        wet, fuel, soaked = coverage(
            ["1:0:0:0:1", "0", "1.01:1:0:2:1", "0"], ["0"] * 6,
            [0x1c01, 0, 0x1001, 0, 0, 0, 0x1c01, 0], 2)
        self.assertEqual({0, 4, 6}, wet)
        self.assertEqual({0, 2, 6}, fuel)
        self.assertEqual({0, 6}, soaked)

    def test_wet_empty_space_does_not_require_a_fire_wetness_value(self):
        self.assertEqual(({0}, set(), set()), coverage(["0.1:0:0:0:0"], ["0"], [0], 1))

    def test_dry_top_requires_same_owner_and_directly_adjacent_height(self):
        identity = {0: "wheel", 1: "dam", 2: "cattail", 3: "wheel", 4: "path", 8: "cattail"}
        self.assertEqual({0}, contact_pairs({0, 1, 2}, {3, 4, 8}, 3, identity.__getitem__))

    def test_map_groups_only_after_checking_contacts_and_keeps_overlapping_flags(self):
        tile = tile_summary({0, 129, 2, 16383}, {0, 129, 2}, {0}, {129})
        self.assertEqual(4096, len(tile))
        self.assertEqual("f3", tile[63 * 64:63 * 64 + 2])
        self.assertEqual("1", tile[63])
        self.assertEqual(4093, tile.count("0"))

    def test_reject_malformed_columns_and_dry_submerged_fuel(self):
        water = "1:0:0:0:1"
        for columns, terrain, word in [([water], "1", 0), ([water, water], "0", 0),
                                        (["nan:0:0:0:1"], "0", 0), (["1:0:0:1:1"], "0", 0),
                                        ([water], "0", 0x1801)]:
            with self.subTest(columns=columns, terrain=terrain, word=word), self.assertRaises(ValueError):
                coverage(columns, [terrain], [word], 1)


if __name__ == "__main__":
    unittest.main()
