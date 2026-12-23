import struct
import unittest

from badtide import (FuelAboveWater, check_crossings, check_liquids, contact_pairs,
                     coverage, fuel_above_water, tile_summary)


class CoverageTests(unittest.TestCase):
    def test_depth_splits_by_height_before_map_projection(self):
        # Two columns at x0 separated by an air gap. Above-water fuel stays dry.
        wet, fuel, soaked = coverage(
            ["1:0:0:0:1", "0", "1.01:1:0:2:1", "0"], ["0"] * 6,
            [0x1c01, 0, 0x1001, 0, 0, 0, 0x1c01, 0], 2)
        self.assertEqual({0: 8, 4: 9, 6: 9}, wet)
        self.assertEqual({0, 2, 6}, fuel)
        self.assertEqual({0, 6}, soaked)

    def test_wet_empty_space_does_not_require_a_fire_wetness_value(self):
        self.assertEqual(({0: 8}, set(), set()), coverage(["0.1:0:0:0:0"], ["0"], [0], 1))

    def test_checks_contamination_by_height_and_ignores_overflow_and_old_depth(self):
        water = ["0.5:0:0:0:1", "0:1:5:0:2", "1:1e-8:0:2:0", "0"]
        wet, _, _ = coverage(water, ["0"] * 6, [0] * 6, 2)
        air = struct.pack("<6I", 0xC00008, 0, 0, 0, 0xB00009, 0)
        self.assertEqual({0: 8, 4: 9}, wet)
        self.assertEqual(dict(clean=1, contaminated=1), check_liquids(wet, ["0"] * 6, [0] * 6, air, 2))

    def test_soil_and_owned_fuel_override_the_liquid_material(self):
        terrain = ["1", "0", "0", "0"]
        owners = [0, 0, 0, 1]
        wet = {2: 8, 3: 9}
        result = check_liquids(wet, terrain, owners, struct.pack("<4I", 1, 0, 1, 4), 2)
        self.assertEqual(dict(clean=0, contaminated=0), result)

    def test_rejects_missing_swapped_stale_and_incorrectly_masked_liquid(self):
        for a, b in [(0, 0), (8, 0), (9, 8), (0x19, 0)]:
            with self.subTest(a=a, b=b), self.assertRaisesRegex(ValueError, "liquid material"):
                check_liquids({0: 9}, ["0", "0"], [0, 0], struct.pack("<2I", a, b), 1)

    def test_dry_top_requires_same_owner_and_directly_adjacent_height(self):
        identity = {0: "wheel", 1: "dam", 2: "cattail", 3: "wheel", 4: "path", 8: "cattail"}
        self.assertEqual({0}, contact_pairs({0, 1, 2}, {3, 4, 8}, 3, identity.__getitem__))

    def test_crossings_follow_previous_dry_slots_at_the_native_water_height(self):
        previous = {0: ("platform", 1), 2: ("warehouse", 3), 3: ("wheel", 2)}
        # Cell 1 was already damp. Cell 2 is a different building above the new contact.
        soaked = {0: ("platform", 1), 1: ("wheel", 1)}
        dry = {2: ("warehouse", 3), 3: ("wheel", 2)}
        exposed = FuelAboveWater(previous, {1: ("wheel", 1)})
        self.assertEqual(({0}, {1}), check_crossings({0: 9, 1: 9}, soaked, dry, exposed, 2))

    def test_saturation_alone_does_not_mean_a_tile_was_under_water(self):
        # Both lower tiles hold saturated fuel. Only the second was submerged.
        slots = [("gate", 1), ("cattail", 1), ("platform", 1), ("path", 1)]
        exposed = fuel_above_water(set(range(4)), {1}, [0x1c01, 0x1c01, 0x1401, 0x1001], slots.__getitem__)
        submerged = {0: slots[0], 1: ("new plant", 1), 2: slots[2]}
        wet = {i: 9 for i in submerged}
        self.assertEqual((set(), {0, 2}), check_crossings(wet, submerged, {3: slots[3]}, exposed, 3))

    def test_damp_support_keeps_its_owner_slot_and_the_dry_floor_above(self):
        exposed = FuelAboveWater({1: ("path", 2)}, {0: ("gate", 1)})
        for soaked in ({}, {0: ("other", 1)}, {0: ("gate", 2)}):
            with self.subTest(soaked=soaked), self.assertRaisesRegex(ValueError, "submerged"):
                check_crossings({0: 9}, soaked, exposed.dry, exposed, 1)
        with self.assertRaisesRegex(ValueError, "above"):
            check_crossings({0: 9}, exposed.damp, {}, exposed, 1)

    def test_water_reaching_both_layers_checks_both_slots_as_submerged(self):
        previous = {0: ("wheel", 1), 1: ("wheel", 2)}
        self.assertEqual(({0, 1}, set()), check_crossings({0: 9, 1: 9}, previous, {}, FuelAboveWater(previous, {}), 1))

    def test_crossing_rejects_missing_fuel_new_owner_or_new_slot(self):
        for soaked in ({}, {0: ("replacement", 1)}, {0: ("platform", 2)}):
            with self.subTest(soaked=soaked), self.assertRaisesRegex(ValueError, "submerged"):
                check_crossings({0: 9}, soaked, {}, FuelAboveWater({0: ("platform", 1)}, {}), 1)

    def test_crossing_keeps_the_dry_floor_above_even_on_another_owner(self):
        soaked = {0: ("platform", 1)}
        previous = {**soaked, 1: ("warehouse", 3)}
        for dry in ({}, {1: ("warehouse", 2)}):
            with self.subTest(dry=dry), self.assertRaisesRegex(ValueError, "above"):
                check_crossings({0: 9}, soaked, dry, FuelAboveWater(previous, {}), 1)

    def test_map_groups_only_after_checking_contacts_and_keeps_overlapping_flags(self):
        tile = tile_summary({0, 129, 2, 16383}, {0, 129, 2}, {0}, {129})
        self.assertEqual(4096, len(tile))
        self.assertEqual("f3", tile[63 * 64:63 * 64 + 2])
        self.assertEqual("1", tile[63])
        self.assertEqual(4093, tile.count("0"))

    def test_reject_malformed_columns_and_dry_submerged_fuel(self):
        water = "1:0:0:0:1"
        for columns, terrain, word in [([water], "1", 0), ([water, water], "0", 0),
                                        (["1:nan:0:0:1"], "0", 0), (["0:0:-1:0:0"], "0", 0),
                                        (["nan:0:0:0:1"], "0", 0), (["1:0:0:1:1"], "0", 0),
                                        ([water], "0", 0x1801)]:
            with self.subTest(columns=columns, terrain=terrain, word=word), self.assertRaises(ValueError):
                coverage(columns, [terrain], [word], 1)


if __name__ == "__main__":
    unittest.main()
