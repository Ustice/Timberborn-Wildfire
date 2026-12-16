from types import SimpleNamespace
from unittest import TestCase

from growth import explain


def field():
    return SimpleNamespace(cells=[0] * 16000, plants={}, growth={})


class GrowthTest(TestCase):
    def test_only_complete_new_trees_in_equally_wet_space(self):
        start, a, b = field(), field(), field()
        a.plants[104] = "Birch"
        a.cells[104], a.cells[5104] = 0x1502, 0x1102
        start.cells[104] = b.cells[104] = 0x400
        b.plants[186] = "Pine"
        b.cells[186] = b.cells[5186] = b.cells[10186] = 0x1308
        changes = {104, 5104, 186, 5186, 10186, 50}
        self.assertEqual(explain(start, a, b, changes), (2, 3, [50]))
        for word in (0x1102, 0x1503, 0x1512, 0x3502):
            a.cells[104] = word
            self.assertEqual(explain(start, a, b, changes), (0, 3, [50, 104, 5104]))
        a.cells[104] = 0x1502
        a.cells[5186] = 1
        start.plants[104] = "Birch"
        self.assertEqual(explain(start, a, b, changes), (0, 0, sorted(changes)))

    def test_local_or_incomplete_growth_is_unexplained(self):
        start, a, b = field(), field(), field()
        a.plants[23] = a.plants[15888] = "Birch"
        a.cells[23] = a.cells[5023] = a.cells[15888] = 0x1102
        self.assertEqual(explain(start, a, b, {23, 5023, 15888}), (0, 0, [23, 5023, 15888]))

    def test_distant_oak_and_blueberry_are_diagnostics_only(self):
        start, a, b = field(), field(), field()
        a.plants[565] = "Oak"
        a.cells[565], a.cells[5565], a.cells[10565] = 0x150f, 0x110f, 0x110f
        b.cells[565] = start.cells[565] = 0x400
        b.plants[82] = "BlueberryBush"
        b.cells[82] = 0x1101
        changes = {565, 5565, 10565, 82}
        self.assertEqual(explain(start, a, b, changes), (3, 1, []))
        a.cells[10565] = 0
        b.cells[82] |= 0x10
        self.assertEqual(explain(start, a, b, changes), (0, 0, sorted(changes)))

    def test_young_distant_tree_only_explains_the_layers_it_has_grown(self):
        start, a, b = field(), field(), field()
        a.plants[186] = "Pine"
        a.growth[186] = .20
        a.cells[186] = a.cells[5186] = 0x1308
        self.assertEqual(explain(start, a, b, {186, 5186}), (1, 0, [5186]))
        a.growth[186] = .5
        self.assertEqual(explain(start, a, b, {186, 5186}), (2, 0, []))
