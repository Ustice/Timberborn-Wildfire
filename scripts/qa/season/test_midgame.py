import unittest
from types import SimpleNamespace

from compare_import import check_pine, compare_fields
from frames import Interval
from midgame import compare, ignition_sample, native_sites
from workday import summary, windows
from owned_grid import Grid


def tree(x, **state):
    block = dict(Coordinates=dict(X=x, Y=8, Z=0))
    return dict(Template="Pine", Components=dict(BlockObject=block, **state))


def save(targets, **world):
    return None, Grid(b"", b"", b"", targets, b"", b"", {1: "pine"}), world


class IgnitionSampleTests(unittest.TestCase):
    sample = ("wildfire_natural_ignition_opportunity seed=2041634612 roll=40 registered=2019 sampled=64 "
              "no_material=1 observed=63 buildings=1 dead_vegetation=34 inactive=26 wet=2 spent_or_hot=0")
    workshops = " registered_workshops=8 sampled_workshops=8"

    def test_mixed_and_workshop_samples_can_be_compared_in_either_order(self):
        old = ignition_sample(self.sample, packaged=False)
        current = ignition_sample(self.sample + self.workshops, packaged=True)

        def opening(air=0):
            return SimpleNamespace(day=452, time=0, tick=0, phase=0, cells=[1], air=[air])

        for first, second in [(old, current), (current, old)]:
            compare(([opening()], first, 1), ([opening()], second, 1))
            with self.assertRaisesRegex(ValueError, "Opening fields differ"):
                compare(([opening()], first, 1), ([opening(8)], second, 1))
        for extra, packaged in [("", True), (" registered_workshops=8", False), (" sampled_workshops=8", False)]:
            with self.assertRaises(ValueError):
                ignition_sample(self.sample + extra, packaged)

    def test_requires_each_owner_to_have_one_outcome(self):
        sample = self.sample + self.workshops
        for old, new in [("inactive=26", "inactive=27"), ("wet=2", "wet=-1"),
                         ("no_material=1", "no_material=0"), ("registered=2019", "registered=63"),
                         ("observed=63", "observed=0 observed=63"), ("spent_or_hot=0", ""),
                         ("buildings=1 dead_vegetation=34", "buildings=9 dead_vegetation=26"),
                         ("dead_vegetation=34 inactive=26", "dead_vegetation=57 inactive=3")]:
            with self.subTest(new=new), self.assertRaises(ValueError):
                ignition_sample(sample.replace(old, new), packaged=True)


class SiteTests(unittest.TestCase):
    def test_groups_multiple_cells_and_finds_unowned_native_remnant(self):
        dead = tree(3, LivingNaturalResource=dict(IsDead=True),
                    **{"Yielder:Cuttable": dict(Yield=dict(Good="Log", Amount=0))})
        old = save((0, 0, 0), old=dead, distant=tree(8))
        new = save((1, 1, 0), pine=tree(3, Growable=dict(GrowthProgress=0.125)))
        self.assertEqual(native_sites(old, new, [0, 1, 2]),
                         [((3, 8, 0), 2, ["Pine dead Log=0"], ["Pine growth=0.1250"])])

    def test_identifies_the_dead_crop_when_only_one_colony_has_cleared_it(self):
        wheat = dict(Template="Wheat", Components={
            "BlockObject": {"Coordinates": dict(X=45, Y=60, Z=5)},
            "LivingNaturalResource": {"IsDead": True},
            "ContaminatedNaturalResource": {"DyingProgress": 1.0},
        })
        standing = save((1,), crop=wheat)
        standing[1].entities[1] = "crop"
        self.assertEqual(native_sites(save((0,)), standing, [0]),
                         [((45, 60, 5), 1, [], ["Wheat dead contamination progress=100.0%"])])

    def test_changed_site_is_reported_once_per_base_even_when_target_number_is_reused(self):
        old = save((1, 1), pine=tree(3))
        new = save((1, 1), pine=tree(6))
        self.assertEqual(native_sites(old, new, [0]), [((3, 8, 0), 1, ["Pine"], []),
                                                     ((6, 8, 0), 1, [], ["Pine"])])
        self.assertEqual(native_sites(old, old, [0]), [((3, 8, 0), 1, ["Pine"], ["Pine"])])
        self.assertEqual(native_sites(old, new, []), [])


class ImportTests(unittest.TestCase):
    def test_pine_difference_requires_a_new_owner_and_the_original_cut_remnant(self):
        index = 3 + 8 * 128
        targets = (0,) * index + (1,)
        source = save(targets, pine=tree(3))
        planted = save(targets, new=tree(3, Growable=dict(GrowthProgress=0.02)))
        planted[1].entities[1] = "new"
        dead = tree(3, LivingNaturalResource=dict(IsDead=True),
                    **{"Yielder:Cuttable": dict(Yield=dict(Good="Log", Amount=0))})
        stump = save((0,) * len(targets), pine=dead)
        self.assertEqual(check_pine(index, source, planted, stump), (3, 8, 0))
        for live, bare in [(source, stump), (planted, save(stump[1].targets, other=dead)),
                           (planted, save(targets, pine=dead)), (planted, save(stump[1].targets, pine=tree(3)))]:
            with self.subTest(live=live[2], bare=bare[2]), self.assertRaises(ValueError):
                check_pine(index, source, live, bare)

    def test_one_different_cell_still_fails_for_heat_water_fuel_or_smoke(self):
        def state(cell, air=0):
            return SimpleNamespace(day=454, cells=(cell,), air=(air,))
        soil = state(0x0800)
        for changed in [state(0x1b18), state(0x1708), state(0x1b07), state(0x0800, air=8)]:
            with self.subTest(changed=changed), self.assertRaises(ValueError):
                compare_fields([soil], [changed])


class WorkdayTests(unittest.TestCase):
    def test_shift_windows_use_native_ticks_and_advance_through_skipped_intervals(self):
        row = Interval(100, 1, 40, 0, 0)
        rows = [row] * 711
        groups = windows(rows)
        self.assertEqual(summary(groups["wake"]), [39, 100, 100, 39])
        self.assertEqual(len(groups["night"]), 155)
        rows[249] = row._replace(capture=1)  # fire step 250 is native tick 417
        rows[250:252] = [row._replace(steps=2)]
        rows[252] = row._replace(collections=1, ms=90)
        mixed = windows(rows)
        self.assertEqual(summary(mixed["wake"]), [36, 100, 100, 35])
        self.assertEqual(mixed["night"], groups["night"])
        with self.assertRaises(ValueError):
            windows(rows[:-1])
