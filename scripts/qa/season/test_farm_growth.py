import struct
from collections import Counter
from dataclasses import replace
from unittest import TestCase

from farm_growth import check_clock, compare
from owned_grid import Grid, read_grid


def plant(kind, x):
    return {"Template": kind, "Components": {"BlockObject": {"Coordinates": {"X": x, "Y": 0, "Z": 0}}}}


class GrowthTest(TestCase):
    def setUp(self):
        empty = bytes(12)
        self.key = (b"header", 2000000, {})
        grid = Grid(bytes(6), empty, struct.pack("<3I", 1, 1, 1), (0, 0, 1), empty, b"", {1: "old"})
        self.opening = (self.key, grid, {"old": plant("Pine", 2)})
        self.reference = (self.key, replace(grid, targets=(0, 2, 1), entities={1: "old", 2: "a"}),
                          {**self.opening[2], "a": plant("Carrot", 1)})
        self.closing = replace(grid, cells=struct.pack("<3H", 0x1102, 0, 0),
                               companion=struct.pack("<3I", 0x500C04, 1, 1),
                               slots=struct.pack("<3I", 1, 0, 0),
                               targets=(2, 3, 1), entities={1: "old", 2: "new", 3: "b"})
        self.world = {**self.opening[2], "b": plant("Carrot", 1), "new": plant("Birch", 0)}

    def check(self, *, births=1, **changes):
        state = (self.key, replace(self.closing, **changes), self.world)
        return compare(self.opening, self.reference, state, Counter({"+Tree": births}))

    def test_only_the_new_carrot_is_renumbered_when_the_birch_takes_its_number(self):
        self.assertEqual(self.check(), ([("Birch", 0, 0, 0)], 1))
        self.assertEqual(compare(self.opening, self.reference, self.reference, Counter()), ([], 0))

    def test_bush_and_crop_can_arrive_together_without_losing_wetness(self):
        self.world["new"] = plant("BlueberryBush", 0)
        header, grid, world = self.reference
        reference = header, replace(grid, cells=struct.pack("<3H", 0x0C00, 0, 0)), world
        bush = replace(self.closing, cells=struct.pack("<3H", 0x1D01, 0, 0),
                       companion=struct.pack("<3I", 0x500A02, 1, 1))

        def check(births, **changes):
            closing = self.key, replace(bush, **changes), self.world
            return compare(self.opening, reference, closing, births)

        arrivals = Counter({"+Crop": 2})
        arrivals.subtract({"+Crop": 1})  # The reference already planted the carrot.
        self.assertEqual(check(arrivals), ([("BlueberryBush", 0, 0, 0)], 1))
        for counts in (Counter(), Counter({"+Tree": 1}), Counter({"+Crop": 2}), Counter({"+Crop": 1, "-Crop": -1})):
            with self.subTest(counts=counts), self.assertRaises(ValueError):
                check(counts)
        for changes in (dict(cells=struct.pack("<3H", 0x1101, 0, 0)),
                        dict(cells=struct.pack("<3H", 0x1D02, 0, 0)),
                        dict(companion=self.closing.companion), dict(targets=(3, 2, 1))):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                check(arrivals, **changes)

    def test_saplings_cannot_hide_other_changes(self):
        for changes in (
            dict(births=0), dict(births=2), dict(entities={1: "b", 2: "new", 3: "old"}),
            dict(targets=(2, 2, 1)), dict(targets=(3, 2, 1)), dict(targets=(2, 3, 9)),
            dict(cells=struct.pack("<3H", 0x1112, 0, 0)), dict(cells=struct.pack("<3H", 0x1102, 0, 1)),
            dict(slots=bytes(12)), dict(air=b"x"), dict(pending=b"x"), dict(companion=bytes(12)),
        ):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                self.check(**changes)

    def test_native_coordinates_and_species_are_independent_of_target_numbers(self):
        for kind, x in (("Birch", 1), ("Oak", 0), ("Chestnut", 0)):
            self.world["new"] = plant(kind, x)
            with self.subTest(kind=kind, x=x), self.assertRaises(ValueError):
                self.check()

    def test_native_tick_controls_the_allowed_closing_phase(self):
        header = struct.pack("<6I", 4, 1, 256, 256, 33, 44107)
        for elapsed, phase in ((64, 2000000), (65, 8000000)):
            check_clock((header, phase, {}), elapsed, False)
            with self.assertRaisesRegex(ValueError, "clock"):
                check_clock((header, 10000000 - phase, {}), elapsed, False)

    def test_factory_decoder_still_rejects_farm_dimensions(self):
        header = struct.pack("<6I", 4, 1, 256, 256, 33, 44107)
        with self.assertRaisesRegex(ValueError, "Unexpected grid"):
            read_grid(header)
