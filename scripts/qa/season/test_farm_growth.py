import struct
from collections import Counter
from dataclasses import replace
from unittest import TestCase

from farm_growth import check_clock, compare
from owned_grid import Grid, read_grid


def plant(kind, x, progress=None):
    components = {"BlockObject": {"Coordinates": {"X": x, "Y": 0, "Z": 0}}}
    if progress is not None:
        components["Growable"] = {"GrowthProgress": progress}
    return {"Template": kind, "Components": components}


class GrowthTest(TestCase):
    def setUp(self):
        empty = bytes(12)
        self.key = (b"header", 2000000, {})
        grid = Grid(bytes(6), empty, struct.pack("<3I", 1, 1, 1), (0, 0, 1), empty, b"", {1: "old"})
        self.opening = (self.key, grid, {"old": plant("Pine", 2)})
        self.reference = (self.key, replace(grid, targets=(0, 2, 1), entities={1: "old", 2: "a"}),
                          {**self.opening[2], "a": plant("Carrot", 1)})
        self.baseline = Counter({"+Crop": 1})
        self.closing = replace(grid, cells=struct.pack("<3H", 0x1102, 0, 0),
                               companion=struct.pack("<3I", 0x500C04, 1, 1),
                               slots=struct.pack("<3I", 1, 0, 0),
                               targets=(2, 3, 1), entities={1: "old", 2: "new", 3: "b"})
        self.world = {**self.opening[2], "b": plant("Carrot", 1), "new": plant("Birch", 0)}

    def check(self, *, births=1, **changes):
        state = (self.key, replace(self.closing, **changes), self.world)
        return compare(self.opening, self.reference, state, self.baseline, Counter({"+Tree": births, "+Crop": 1}))

    def test_only_the_new_carrot_is_renumbered_when_the_birch_takes_its_number(self):
        self.assertEqual(self.check(), ([], [("Birch", 0, 0, 0)], 1))
        self.assertEqual(compare(self.opening, self.reference, self.reference, self.baseline, self.baseline),
                         ([], [], 0))

    def test_original_growth_must_match_even_when_the_material_stays_the_same(self):
        self.reference[2]["old"] = plant("Pine", 2, .11)
        self.world["new"] = plant("Birch", 0, .01)
        self.world["old"] = plant("Pine", 2, .11)
        self.check()

        for progress in (.1, None):
            self.world["old"] = plant("Pine", 2, progress)
            with self.subTest(progress=progress), self.assertRaisesRegex(ValueError, "growth"):
                self.check()

    def test_short_saves_one_native_tick_apart_can_have_different_growth(self):
        self.reference[2]["old"] = plant("Pine", 2, .1)
        self.world["old"] = plant("Pine", 2, .11)
        self.key = (b"header", 8000000, {})
        self.check()

    def test_bush_and_crop_can_arrive_together_without_losing_wetness(self):
        self.world["new"] = plant("BlueberryBush", 0)
        header, grid, world = self.reference
        reference = header, replace(grid, cells=struct.pack("<3H", 0x0C00, 0, 0)), world
        bush = replace(self.closing, cells=struct.pack("<3H", 0x1D01, 0, 0),
                       companion=struct.pack("<3I", 0x500A02, 1, 1))

        def check(births, **changes):
            closing = self.key, replace(bush, **changes), self.world
            return compare(self.opening, reference, closing, self.baseline, births)

        arrivals = Counter({"+Crop": 2})
        self.assertEqual(check(arrivals), ([], [("BlueberryBush", 0, 0, 0)], 1))
        for counts in (Counter(), Counter({"+Tree": 1}), Counter({"+Crop": 1}), Counter({"+Crop": 2, "-Crop": 1})):
            with self.subTest(counts=counts), self.assertRaises(ValueError):
                check(counts)
        for changes in (dict(cells=struct.pack("<3H", 0x1101, 0, 0)),
                        dict(cells=struct.pack("<3H", 0x1D02, 0, 0)),
                        dict(companion=self.closing.companion), dict(targets=(3, 2, 1))):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                check(arrivals, **changes)

    def test_vacant_site_only_gains_water_after_a_recorded_passive_exchange(self):
        before = plant("HaulingPost.Folktails", 1)
        before["Components"]["ConstructionSite"] = {}
        opening = self.key, self.opening[1], {**self.opening[2], "post": before}
        after = plant("HaulingPost.Folktails", 1)
        after["Components"]["Inventory:ConstructionSite"] = {}
        world = {"old": self.world["old"], "post": after}
        vacant = replace(self.reference[1], cells=struct.pack("<3H", 0x800, 0, 0), entities={1: "old", 2: "post"})
        bush = replace(self.closing, cells=struct.pack("<3H", 0x1D01, 0, 0), entities={1: "old", 2: "new", 3: "post"},
                       companion=struct.pack("<3I", 0x500A02, 1, 1))
        a = self.key, vacant, world
        b = self.key, bush, {**world, "new": plant("BlueberryBush", 0)}
        post = Counter({"+Structure": 1})
        both = post + Counter({"+Crop": 1})
        # Cell zero is swept when the completed fire step is divisible by 48.
        trace = [(44113, "0:2:6401:3:3")]
        added = [("BlueberryBush", 0, 0, 0)]
        self.assertEqual(compare(opening, a, b, post, both, ticks=240, soil=([], trace)), ([], added, 1))
        self.assertEqual(compare(opening, b, a, both, post, ticks=240, soil=(trace, [])), (added, [], 1))
        # A drier sweep followed by recovery must use the result of each previous sweep.
        cycle = trace + [(44161, "0:2:7425:1:2"), (44209, "0:2:6401:3:3")]
        self.assertEqual(compare(opening, a, b, post, both, ticks=240, soil=([], cycle)), ([], added, 1))
        for wrong in ([], trace * 2, cycle[:-1], [*trace, cycle[-1]], [(44112, trace[0][1])], [(44113, "1:2:6401:3:3")],
                      [(44113, "0:2:6401:3:3,48:0:6401:3:3")], [(44113, "0:2:6401:3:3,48:5:6417:3:3")],
                      [(44113, "0:3:6401:3:3")], [(44113, "0:2:6402:3:3")],
                      [(44113, "0:2:6401:1:3")], [(44113, "0:2:6401:3:1")], [(44113, "overflow")]):
            with self.subTest(wrong=wrong), self.assertRaises(ValueError):
                compare(opening, a, b, post, both, ticks=240, soil=([], wrong))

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

    def test_equal_omissions_in_both_dispatch_logs_cannot_cancel(self):
        with self.assertRaisesRegex(ValueError, "membership"):
            compare(self.opening, self.reference, self.reference, Counter(), Counter())

    def test_different_recruits_on_both_sides_must_rebuild_both_planes(self):
        # Make a fourth slot for a pine unique to the second run.
        def extend(grid, cell=0, properties=1, target=0, slot=0):
            return replace(grid, cells=grid.cells + struct.pack("<H", cell),
                           companion=grid.companion + struct.pack("<I", properties),
                           targets=grid.targets + (target,), slots=grid.slots + struct.pack("<I", slot))

        left = self.key, extend(self.closing), self.world
        grid = extend(self.reference[1], 0x1308, 0x500C04, 3, 1)
        right = self.key, replace(grid, entities={**grid.entities, 3: "pine"}), {
            **self.reference[2], "pine": plant("Pine", 3)}
        events = Counter({"+Tree": 1, "+Crop": 1})
        for a, b, first, second in [(left, right, "Birch", "Pine"), (right, left, "Pine", "Birch")]:
            removed, added, moved = compare(self.opening, a, b, events, events)
            self.assertEqual((removed[0][0], added[0][0], moved), (first, second, 1))
            bad = self.key, replace(a[1], slots=bytes(16)), a[2]
            with self.assertRaises(ValueError):
                compare(self.opening, bad, b, events, events)

    def test_matches_by_species_cannot_hide_an_unbound_sapling(self):
        unbound = self.key, self.reference[1], {**self.reference[2], "ghost": plant("Birch", 0)}
        with self.assertRaises(ValueError):
            compare(self.opening, unbound, unbound, self.baseline, self.baseline)

    def test_identical_outputs_cannot_hide_a_displaced_or_doubled_recruit(self):
        events = Counter({"+Tree": 1, "+Crop": 1})
        for mutation in (dict(targets=(3, 2, 1)), dict(targets=(2, 2, 1)), dict(slots=bytes(12)),
                         dict(companion=bytes(12)), dict(cells=struct.pack("<3H", 0x1308, 0, 0))):
            bad = self.key, replace(self.closing, **mutation), self.world
            with self.subTest(mutation=mutation), self.assertRaises(ValueError):
                compare(self.opening, bad, bad, events, events)

    def test_long_replays_require_the_same_completed_hauling_post_and_retirements(self):
        before = plant("HaulingPost.Folktails", 1)
        before["Components"]["ConstructionSite"] = {}
        opening = self.key, self.opening[1], {**self.opening[2], "post": before}
        after = plant("HaulingPost.Folktails", 1)
        after["Components"]["Inventory:ConstructionSite"] = {}
        grid = replace(self.reference[1], entities={1: "old", 2: "post"}, targets=(0, 2, 0))
        state = self.key, grid, {"post": after}
        counts = Counter({"+Structure": 1, "-Tree": 1})
        self.assertEqual(compare(opening, state, state, counts, counts, ticks=240), ([], [], 0))
        active = self.key, replace(grid, targets=(0, 2, 1)), state[2]
        with self.assertRaisesRegex(ValueError, "retired"):
            compare(opening, active, active, counts, counts, ticks=240)
        retained = self.key, grid, {**state[2], "old": self.opening[2]["old"]}
        with self.assertRaisesRegex(ValueError, "retired"):
            compare(opening, retained, state, Counter({"+Structure": 1}), counts, ticks=240)
        with self.assertRaisesRegex(ValueError, "existing owner"):
            compare(opening, state, state, counts, counts)
        after["Components"]["ConstructionSite"] = {}
        with self.assertRaisesRegex(ValueError, "existing owner"):
            compare(opening, state, state, counts, counts, ticks=240)

    def test_long_run_checks_its_own_phase_and_step(self):
        header = struct.pack("<6I", 4, 1, 256, 256, 33, 44212)
        check_clock((header, 8000000, {}), 240, 240)
        for elapsed, ticks in ((241, 240), (240, 64), (64, 240)):
            with self.assertRaisesRegex(ValueError, "Wrong point"):
                check_clock((header, 8000000, {}), elapsed, ticks)

    def test_native_tick_controls_the_allowed_closing_phase(self):
        header = struct.pack("<6I", 4, 1, 256, 256, 33, 44107)
        for elapsed, phase in ((64, 2000000), (65, 8000000)):
            check_clock((header, phase, {}), elapsed, 64)
            with self.assertRaisesRegex(ValueError, "clock"):
                check_clock((header, 10000000 - phase, {}), elapsed, 64)

    def test_factory_decoder_still_rejects_farm_dimensions(self):
        header = struct.pack("<6I", 4, 1, 256, 256, 33, 44107)
        with self.assertRaisesRegex(ValueError, "Unexpected grid"):
            read_grid(header)
