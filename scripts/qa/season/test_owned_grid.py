import unittest
from dataclasses import replace

from owned_grid import Grid, compare, end_of_change


def entity(kind="RecoveredGoodStack", amount=2):
    return {"Template": kind, "Components": {
        "BlockObject": {"Coordinates": {"X": 3, "Y": 4, "Z": 5}},
        "Inventory:Stack": {"Storage": {"Goods": [{"Good": "Log", "Amount": amount}]}}}}


def fixture():
    a = Grid(b"a", b"b", b"c", (1, 1, 0), b"d", b"e", {1: "old"})
    b = replace(a, targets=(2, 2, 0), entities={2: "new"})
    return (1, a, {"old": entity()}), (1, b, {"new": entity()})


class GridTests(unittest.TestCase):
    def test_optional_changes_keep_the_binding_table_aligned(self):
        change = bytes(4) + bytes([1, 4, 3]) + bytes(14) + bytes([1, 255])
        self.assertEqual(end_of_change(change, 0, False), len(change))
        self.assertEqual(end_of_change(change + bytes([1]), 0, True), len(change) + 1)
        for bad in (change[:-1], bytes(4) + bytes([2]) + change):
            with self.assertRaises(ValueError):
                end_of_change(bad, 0, False)

    def test_new_stacks_may_be_renumbered_but_original_owners_cannot_change(self):
        first, second = fixture()
        self.assertEqual(compare(first, second, set()), {"renumbered cells": 2, "RecoveredGoodStack": 1})
        with self.assertRaisesRegex(ValueError, "Original"):
            compare(first, second, {"old"})

    def test_same_number_does_not_hide_a_new_owner_or_changed_goods(self):
        first, (key, _, _) = fixture()
        same_number = replace(first[1], entities={1: "new"})
        for replacement in (entity("Oak"), entity(amount=1), entity("Unknown")):
            with self.assertRaises(ValueError):
                compare(first, (key, same_number, {"new": replacement}), set())

    def test_reject_split_bindings_and_changed_commands(self):
        first, (key, grid, entities) = fixture()
        for bad in (replace(grid, targets=(1, 2, 0)), replace(grid, pending=b""), replace(grid, slots=b"z")):
            with self.assertRaises(ValueError):
                compare(first, (key, bad, entities), set())
