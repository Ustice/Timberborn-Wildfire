import struct
from unittest import TestCase

from delivery import check_growth


def branch(*, cell=0, y=43, tree=False):
    cells = bytearray(10000)
    struct.pack_into("<H", cells, 2 * (100*y + 12), cell)
    birch = {"Template": "Birch", "Components": {
        "Growable": {"GrowthProgress": 0.0024},
        "BlockObject": {"Coordinates": {"X": 12, "Y": y, "Z": 0}},
    }}
    return ({"sapling": birch} if tree else {}, cells)


class DeliveryReplayTest(TestCase):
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
