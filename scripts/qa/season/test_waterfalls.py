import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from waterfalls import burning_tiles, first_new_tile, preparation, receipts, spray_aftermath, supply
from waterfalls_timing import check_wind, schedules, verify_controls


class WaterfallsTests(unittest.TestCase):
    def test_ring_removes_all_four_neighbours_and_preserves_the_burning_pine(self):
        for mode in ("paused", "active"):
            self.assertEqual(preparation(mode), (mode, set()))
            _, pair = preparation(mode+"-gap")
            role, ring = preparation(mode+"-ring")
            self.assertEqual(role, mode)
            self.assertEqual(len(pair), 2)
            self.assertEqual(ring - pair, {(69, 80, 5), (70, 81, 5)})
            self.assertNotIn((70, 80, 5), ring)
        for value in ("paused-", "other-ring", "active-gap-ring"):
            with self.assertRaises(ValueError):
                preparation(value)

    def test_only_confirmed_sprays_belong_to_the_next_settled_grid(self):
        aim = 'wildfire_warden beaver=abcd phase=AwaitingApplication cell=76 status="Applying water"'
        hit = 'wildfire_warden beaver=abcd phase=Returning cell=76 status="Water applied"'
        first = "WATERFALLS settled=24"
        last = "WATERFALLS settled=25"
        self.assertEqual(receipts("\n".join([first, aim, hit, last]), [24, 25]), {25: ("abcd", 76)})
        self.assertEqual(receipts("\n".join([first, aim, last]), [24, 25]), {})
        for lines in ([hit, first, hit], [first, last, hit], [first, hit, hit, last], [last, first]):
            with self.subTest(lines=lines), self.assertRaises(ValueError):
                receipts("\n".join(lines), [24, 25])

    def test_count_held_water_and_station_water_but_exclude_other_goods(self):
        def store(good, amount):
            return {"Storage": {"Goods": [{"Good": good, "Amount": amount}]}}
        post = {"Components": {"Inventory:Wildfire.WardenStation": store("Water", 15),
                               "Inventory:ConstructionSite": store("Log", 20)}}
        worker = {"Components": {"Inventory:Wildfire.WardenEquipment": store("Water", 1)}}
        self.assertEqual(supply(post)+supply(worker), 16)
        with self.assertRaises(ValueError):
            supply({"Components": {"Inventory:Wildfire.WardenEquipment": store("WildfireFoam", 1)}})

    def test_fire_on_a_new_tile_excludes_vertical_spread_and_spent_flames(self):
        flame = (0x2005, 0)
        steps = {15: {16384: flame, 1: (0x2000, 0)}, 16: {16385: flame}}
        opening = [0x2005, 0]
        self.assertIsNone(first_new_tile(opening, steps, [(8, 15)]))
        self.assertEqual(first_new_tile(opening, steps, [(8, 15), (10, 16)]), 10)

    def test_a_higher_flame_at_impact_is_distinct_from_the_target_relighting(self):
        flame = (0x2005, 0)
        steps = {19: {1: flame}, 20: {16385: flame}, 21: {1: (0x2000, 0)}, 22: {1: flame}}
        self.assertEqual(spray_aftermath(steps, 20, 1), (True, 2))
        steps[20] = {2: flame, 16385: (0x2000, 0)}
        steps[22] = {}
        self.assertEqual(spray_aftermath(steps, 20, 1), (False, None))

    def test_panel_counts_a_stack_once_and_respects_the_spherical_boundary(self):
        def cell(dx, z):
            return 69+dx+128*(77+128*z)
        flame = 0x2005
        rows = {cell(0, 5): flame, cell(0, 7): flame, cell(20, 5): flame,
                cell(-20, 6): flame, cell(1, 5): 0x2000, cell(2, 5): 0x00ff}
        self.assertEqual(burning_tiles(rows.items()), 2)

    def test_timing_plan_keeps_one_target_and_a_separate_recorded_sequence(self):
        shots = {20: ("worker", 7), 25: ("worker", 9), 61: ("worker", 4)}
        plans = schedules(12, 7, 15, shots)
        self.assertEqual(plans, {"0": [], "1": [(1, 7)], "2": [(2, 7)], "3": [(3, 7)],
                                 "8": [(8, 7)], "recorded": [(8, 7), (13, 9)]})
        for args in [(13, 7, 15), (12, 8, 15), (12, 7, 20)]:
            with self.subTest(args=args), self.assertRaises(ValueError):
                schedules(*args, shots)

    def test_control_checks_every_hot_word_even_with_the_same_flame_count(self):
        with TemporaryDirectory() as tmp:
            folder = Path(tmp)
            path = folder / "hot-recorded.txt"
            controls = {"recorded": {59: {1: (0x2005, 0), 2: (0x10, 0)}, 60: {9: (0, 8)}}}
            path.write_text("1 1:8197 2:16\n2\n")
            verify_controls(folder, 2, controls)
            for row in ("1:8196 2:16", "1:8197", "1:8197 2:32", "3:8197 2:16"):
                path.write_text(f"1 {row}\n2\n")
                with self.subTest(row=row), self.assertRaises(ValueError):
                    verify_controls(folder, 2, controls)

    def test_wind_must_match_through_the_last_replayed_step(self):
        with TemporaryDirectory() as tmp:
            left, right = Path(tmp), Path(tmp) / "other"
            right.mkdir()
            pair = [(folder, [59, 60, 61]) for folder in (left, right)]
            held = "59\t1\t0\t0.4\n60\t1\t0\t0.4\n61\t1\t0\t0.4\n"
            (left / "wind.tsv").write_text(held)
            (right / "wind.tsv").write_text(held.replace("61\t1", "61\t-1"))
            check_wind(59, pair)
            for changed in (held.replace("60\t1", "60\t-1"), held.replace("0.4", "0.2")):
                (right / "wind.tsv").write_text(changed)
                with self.assertRaises(ValueError):
                    check_wind(59, pair)
