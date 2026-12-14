import unittest

from midgame import native_sites
from owned_grid import Grid


def tree(x, **state):
    block = dict(Coordinates=dict(X=x, Y=8, Z=0))
    return dict(Template="Pine", Components=dict(BlockObject=block, **state))


def save(targets, **world):
    return None, Grid(b"", b"", b"", targets, b"", b"", {1: "pine"}), world


class SiteTests(unittest.TestCase):
    def test_groups_multiple_cells_and_finds_unowned_native_remnant(self):
        dead = tree(3, LivingNaturalResource=dict(IsDead=True),
                    **{"Yielder:Cuttable": dict(Yield=dict(Good="Log", Amount=0))})
        old = save((0, 0, 0), old=dead, distant=tree(8))
        new = save((1, 1, 0), pine=tree(3, Growable=dict(GrowthProgress=0.125)))
        self.assertEqual(native_sites(old, new, [0, 1, 2]),
                         [((3, 8, 0), 2, ["Pine dead Log=0"], ["Pine growth=0.1250"])])

    def test_changed_site_is_reported_once_per_base_even_when_target_number_is_reused(self):
        old = save((1, 1), pine=tree(3))
        new = save((1, 1), pine=tree(6))
        self.assertEqual(native_sites(old, new, [0]), [((3, 8, 0), 1, ["Pine"], []),
                                                     ((6, 8, 0), 1, [], ["Pine"])])
        self.assertEqual(native_sites(old, old, [0]), [((3, 8, 0), 1, ["Pine"], ["Pine"])])
        self.assertEqual(native_sites(old, new, []), [])
