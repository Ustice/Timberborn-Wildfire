import unittest
from types import SimpleNamespace

from ash_capacity import check_ground, check_outputs


def reading(tick, *ash):
    return SimpleNamespace(tick=tick, air=[value << 9 for value in ash])


def inventory(**items):
    return {"Storage": {"Goods": [{"Good": key, "Amount": amount} for key, amount in items.items()]}}


class AshCapacityTests(unittest.TestCase):
    def test_reopening_does_not_move_or_regrade_the_piles(self):
        before = reading(13, 1, 2)
        check_ground(before, reading(31, 1, 2), 2)
        for changed in [(2, 1), (1, 2 | 8)]:
            with self.subTest(changed=changed), self.assertRaises(ValueError):
                check_ground(before, reading(58, *changed), 3)

    def test_one_open_slot_requires_one_clean_pickup(self):
        before = reading(58, 1, 2, 1 | 8)
        check_ground(before, reading(105, 1, 1, 1 | 8), 4)
        # All three lose one unit in total.
        for changed in [(2, 0, 1 | 8), (1, 2, 0), (1, 1, 1)]:
            with self.subTest(changed=changed), self.assertRaises(ValueError):
                check_ground(before, reading(105, *changed), 4)

    def test_gatherer_must_visit_the_depleted_tile_while_the_slot_is_open(self):
        def visit(tick, actor=4, position="3,2,1", action="AshHarvestExecutor"):
            return f"{tick}\t{actor}\t{position}\tClear\tClear\t-\tAshHarvestBehavior\t{action}"

        cell = 3 + 128 * (2 + 128)
        before = SimpleNamespace(tick=58, air=[0] * cell + [2 << 9])
        after = SimpleNamespace(tick=105, air=[0] * cell + [1 << 9])
        neighbor = visit(59, position="4,2,1")
        bystander = visit(60, actor=5, action="WalkInsideExecutor")
        check_ground(before, after, 4, [neighbor, visit(60), bystander])

        for rows in ([], [visit(58)], [visit(106)], [visit(60, position="3,2,0")],
                     [neighbor, bystander], [visit(60), visit(61, actor=5)],
                     [visit(40), visit(60)], [visit(60), visit(120)]):
            with self.subTest(rows=rows), self.assertRaises(ValueError):
                check_ground(before, after, 4, rows)

    def test_mixed_panel_requires_a_paused_clock_and_separate_bins(self):
        saved = reading(105, 1)
        check_ground(saved, saved, 5)
        with self.assertRaises(ValueError):
            check_ground(saved, reading(106, 1), 5)

        bins = {"Inventory:Wildfire.FertileAshOutput": inventory(FertileAsh=18, ContaminatedAsh=2),
                "Inventory:SimpleOutputInventory": inventory(Berries=3)}
        check_outputs({"Components": bins}, mixed=True)
        bins["Inventory:Wildfire.FertileAshOutput"] = inventory(FertileAsh=18)
        bins["Inventory:SimpleOutputInventory"] = inventory(Berries=3, ContaminatedAsh=2)
        with self.assertRaises(ValueError):
            check_outputs({"Components": bins}, mixed=True)
