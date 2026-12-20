import struct
from unittest import TestCase

from delivery import check_growth


def branch(*, cell=0, y=43, tree=False, species="Birch"):
    cells = bytearray(10000)
    struct.pack_into("<H", cells, 2 * (100*y + 12), cell)
    sapling = {"Template": species, "Components": {
        "Growable": {"GrowthProgress": 0.0024},
        "BlockObject": {"Coordinates": {"X": 12, "Y": y, "Z": 0}},
    }}
    return ({"sapling": sapling} if tree else {}, cells)


class DeliveryReplayTest(TestCase):
    def test_receiving_review_needs_exact_pine_fuel_and_preserved_moisture(self):
        dry, damp = branch(), branch(cell=0x0400)
        pine = branch(cell=0x1308, tree=True, species="Pine")
        wet_pine = branch(cell=0x1708, tree=True, species="Pine")
        check_growth(dry, pine, dry, incoming=True)
        check_growth(damp, damp, wet_pine, incoming=True)
        for original, left, right in ((dry, wet_pine, dry), (damp, pine, damp), (damp, dry, wet_pine),
                                      (dry, branch(cell=0x1308, tree=True), dry),
                                      (dry, branch(cell=0x1308), dry),
                                      (damp, branch(cell=0x1718, tree=True, species="Pine"), damp)):
            with self.assertRaisesRegex(ValueError, "Unexplained"):
                check_growth(original, left, right, incoming=True)
        with self.assertRaisesRegex(ValueError, "Unexplained"):
            check_growth(dry, pine, dry)

    def test_distant_birth_needs_native_evidence_and_unchanged_water_and_heat(self):
        empty = branch()
        birth = branch(tree=True, cell=0x1102)
        check_growth(empty, birth, empty)
        check_growth(empty, empty, birth)
        for invalid in (branch(cell=0x1102), branch(tree=True, cell=0x1502), branch(tree=True, cell=0x1112),
                        branch(tree=True, cell=0x1103), branch(tree=True, cell=0x1102, y=10)):
            with self.assertRaisesRegex(ValueError, "Unexplained"):
                check_growth(empty, invalid, empty)
        for original in (birth, branch(cell=0x0400), branch(tree=True)):
            with self.assertRaisesRegex(ValueError, "Unexplained"):
                check_growth(original, birth, empty)
