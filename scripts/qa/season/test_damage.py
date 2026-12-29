import base64
from unittest import TestCase

from damage import building_damage, tree_damage


class DamageTests(TestCase):
    @staticmethod
    def burn(key, points=2, tick=11):
        encoded = base64.b64encode(key.encode()).decode()
        return f"BURN\t{encoded}\t{points}\t{tick}"

    @staticmethod
    def read(*lines):
        return building_damage({"Singletons": {"WildfireRuntime": {"Snapshot": "\n".join(lines)}}})

    def test_same_damage_at_another_tick_changes_the_record(self):
        for family in ("structure", "stockpile"):
            key = family + ":entity:owner"
            with self.subTest(family=family):
                self.assertNotEqual(self.read(self.burn(key)), self.read(self.burn(key, tick=12)))

    def test_damage_uses_native_point_and_tick_ranges(self):
        for points, tick in [(-1, 0), (2**31, 1), (1, -1), (1, 2**32)]:
            with self.subTest(points=points, tick=tick), self.assertRaisesRegex(ValueError, "Invalid burn damage"):
                self.read(self.burn("structure:entity:house", points, tick))

    def test_duplicate_owner_cannot_hide_a_changed_row(self):
        key = "stockpile:entity:store"
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            self.read(self.burn(key, points=0, tick=0), self.burn(key))

    def test_charged_buildings_keep_their_family_and_ignore_order(self):
        house = self.burn("structure:entity:house")
        store = self.burn("stockpile:entity:store", points=5)
        damage = self.read(house, store, self.burn("tree_cuttable:entity:oak"), self.burn("structure:entity:new", 0, 0))
        self.assertEqual(damage, self.read(store, house))
        self.assertEqual(set(damage), {"structure:entity:house", "stockpile:entity:store"})

    def test_tree_and_building_records_with_the_same_id_stay_separate(self):
        snapshot = "\n".join([self.burn("stockpile:entity:owner", points=9), self.burn("tree_cuttable:entity:owner")])
        trees = tree_damage({"Snapshot": snapshot})
        self.assertEqual(set(trees), {"owner"})
        self.assertEqual((trees["owner"].points, trees["owner"].last_damaged_tick), (2, 11))
