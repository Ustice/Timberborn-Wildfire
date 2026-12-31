import unittest
from types import SimpleNamespace

from ash_capacity import check_full_bin, check_ground, check_outputs, check_panel, check_shift


def reading(tick, *ash):
    return SimpleNamespace(tick=tick, air=[value << 9 for value in ash])


def inventory(**items):
    return {"Storage": {"Goods": [{"Good": key, "Amount": amount} for key, amount in items.items()]}}


class AshCapacityTests(unittest.TestCase):
    def test_panel_requires_one_reading_per_stage_in_order(self):
        rows = [f"ASH_CAP stage={i} work={work} stock=20 warn=False empty=False"
                for i, work in enumerate([True, False, True, True, True], 1)]
        check_panel("\nother log entry\n".join(rows))
        for changed in (rows[::-1], rows + [rows[-1].replace("warn=False", "warn=True")]):
            with self.assertRaises(ValueError):
                check_panel("\n".join(changed))

    def test_saved_hours_and_clock_must_support_the_reported_break(self):
        def clock(time, tick, phase):
            return SimpleNamespace(day=218, time=218 * 768 + time, tick=tick, phase=phase, seed=42)

        start = clock(0, 1443, 6_000_000)
        off = clock(51, 1474, 2_000_000)
        check_shift(start, off, 1 / 24, 2)
        check_shift(start, clock(96, 1501, 2_000_000), 16 / 24, 3)
        # The native clock can advance once without another fire step.
        check_shift(start, clock(175, 1548, 6_000_000), 16 / 24, 5)
        with self.assertRaisesRegex(ValueError, "diverged"):
            check_shift(start, clock(175, 1548, 0), 16 / 24, 5)
        with self.assertRaisesRegex(ValueError, "length"):
            check_shift(start, off, 16 / 24, 2)
        with self.assertRaisesRegex(ValueError, "outside"):
            check_shift(start, clock(21, 1456, 2_000_000), 1 / 24, 2)
        with self.assertRaisesRegex(ValueError, "later"):
            check_ground(reading(1456, 1), reading(1456, 1), 2)

    def test_capacity_belongs_to_the_same_flag_and_must_be_released(self):
        flag = {"Id": "flag", "Template": "GathererFlag.IronTeeth", "Components": {
            "BlockObject": {"Coordinates": {"X": 59, "Y": 65, "Z": 16}},
            "Inventory:Wildfire.FertileAshOutput": inventory(FertileAsh=20)}}
        slot = {"Inventory": "other:Wildfire.FertileAshOutput"}
        worker = {"Template": "BeaverAdult", "Components": {"GoodReserver": {"CapacityReservation": slot}}}
        rows = {"flag": flag, "worker": worker}
        check_full_bin(rows, "flag", False)
        with self.assertRaisesRegex(ValueError, "Replaced"):
            check_full_bin(rows, "original", False)
        slot["Inventory"] = "flag:Wildfire.FertileAshOutput"
        with self.assertRaisesRegex(ValueError, "slot"):
            check_full_bin(rows, "flag", False)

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
