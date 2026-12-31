from copy import deepcopy
import unittest

from harvest import check_receipts, check_restart, check_spent, check_wheat_handoff, jobs


class HarvestReceipts(unittest.TestCase):
    crop = "HARVEST crop=hit result=Applied loss=2"
    walking = "HARVEST crop=walking result=Applied loss=2"
    other = "HARVEST completed=other paid=2 remaining=0"
    finish = "HARVEST finished"

    def test_both_claims_lose_exactly_two_units_once_before_the_neighbor_collects(self):
        check_receipts("farm-burn", "\n".join([self.crop, self.walking, self.other, self.finish]))
        for hit in ("", self.crop + "0", self.crop + "\n" + self.crop, self.crop.replace("Applied", "Failed")):
            with self.subTest(hit=hit), self.assertRaises(ValueError):
                check_receipts("farm-burn", "\n".join([hit, self.walking, self.other, self.finish]))

    def test_reload_cannot_repeat_a_burn_or_pay_a_burned_worker(self):
        for mode, burn in (("harvest", "HARVEST death=Applied stump=Applied"), ("farm", self.crop)):
            check_receipts(mode+"-resume", "\n".join([self.other, self.finish]))
            for extra in (burn, self.other, self.other.replace("other", "hit"), self.finish):
                with self.subTest(mode=mode, extra=extra), self.assertRaises(ValueError):
                    check_receipts(mode+"-resume", "\n".join([extra, self.other, self.finish]))

    def test_controls_allow_independent_workers_to_finish_in_either_order(self):
        hit = self.other.replace("other", "hit")
        for first, second in ((hit, self.other), (self.other, hit)):
            check_receipts("harvest-control", "\n".join([first, second, self.finish]))
        with self.assertRaises(ValueError):
            check_receipts("harvest-control", "\n".join([hit, self.finish, self.other]))

    def test_dry_wheat_cannot_hide_an_unexpected_payment_label(self):
        check_receipts("grain-dry", self.finish)
        with self.assertRaises(ValueError):
            check_receipts("grain-dry", self.other + "\n" + self.finish)


class InterruptedHarvest(unittest.TestCase):
    def setUp(self):
        offer = dict(Good="Log", Amount=2)
        self.before = {}
        for tree, x, y in (("oak", 82, 42), ("neighbor", 81, 43)):
            self.before[tree] = dict(BlockObject=dict(Coordinates=dict(X=x, Y=y, Z=5)))
            self.before[tree + "Worker"] = dict(
                YielderRemover=dict(ReservedYielder=tree + ":Cuttable", ReservedYield=offer),
                Worker=dict(Workplace=tree + "Flag"),
                GoodReserver=dict(CapacityReservation=dict(Inventory=tree + "Flag:SimpleOutputInventory",
                                                          FixedAmount=True, ConsumeGood=False, GoodAmount=offer)),
                BehaviorManager=dict(RunningExecutorId="RemoveYieldExecutor"))
        self.pair = jobs(self.before, False)
        self.spent = deepcopy(self.before)
        self.spent["oakWorker"] = {}
        self.spent["oak"].update({"Yielder:Cuttable": dict(Yield=dict(Good="Log", Amount=0)),
                                  "LivingNaturalResource": dict(IsDead=True)})

    def test_released_only_exhausted_claim(self):
        check_spent(self.before, self.spent, self.pair)

    def test_lingering_capacity_blocks_reassignment(self):
        self.spent["oakWorker"]["GoodReserver"] = self.before["oakWorker"]["GoodReserver"]
        with self.assertRaisesRegex(ValueError, "storage"):
            check_spent(self.before, self.spent, self.pair)

    def test_lost_neighbor_reservation(self):
        self.spent["neighborWorker"]["GoodReserver"] = {}
        with self.assertRaisesRegex(ValueError, "Neighbor"):
            check_spent(self.before, self.spent, self.pair)

    def test_original_job_must_own_the_right_output_and_empty_hands(self):
        for key, value in (("Inventory", "neighborFlag:SimpleOutputInventory"),
                           ("FixedAmount", False), ("ConsumeGood", True)):
            before = deepcopy(self.before)
            before["oakWorker"]["GoodReserver"]["CapacityReservation"][key] = value
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, "unpaid harvest"):
                jobs(before, False)
        self.before["oakWorker"]["GoodCarrier"] = {"CarriedGood": {"Type": "Uncountable"}}
        with self.assertRaisesRegex(ValueError, "unpaid harvest"):
            jobs(self.before, False)

    def test_releasing_one_harvest_cannot_book_stock_or_pay_the_other_worker(self):
        for worker, key, field in (("oakWorker", "GoodReserver", "StockReservation"),
                                   ("neighborWorker", "GoodCarrier", "CarriedGood")):
            spent = deepcopy(self.spent)
            spent[worker][key] = {field: {"GoodAmount": dict(Good="Log", Amount=2)}}
            with self.subTest(key=key), self.assertRaises(ValueError):
                check_spent(self.before, spent, self.pair)

    def test_paused_reload_preserves_fire_and_native_goods_but_allows_a_new_pose(self):
        saved = ({"Snapshot": "field"}, {k: {"Template": "Test", "Components": v} for k, v in self.spent.items()})
        opened = deepcopy(saved)
        actor = opened[1]["neighborWorker"]["Components"]
        actor["CharacterModel"] = {"Pose": "Idle"}
        check_restart(saved, opened)
        actor["Inventory:SimpleOutputInventory"] = {"Storage": {"Goods": [{"Good": "Log", "Amount": 2}]}}
        with self.assertRaisesRegex(ValueError, "stock changed"):
            check_restart(saved, opened)
        opened[0]["Snapshot"] = "different"
        with self.assertRaisesRegex(ValueError, "Fire changed"):
            check_restart(saved, opened)

    def test_reassigned_farmer_needs_a_new_live_plant_and_matching_storage(self):
        offer = dict(Good="Wheat", Amount=3)
        slot = dict(Inventory="farm:SimpleOutputInventory", GoodAmount=offer, FixedAmount=True, ConsumeGood=False)
        farmer = dict(Worker=dict(Workplace="farm"), GoodReserver=dict(CapacityReservation=slot),
                      BehaviorManager=dict(RunningExecutorId="WalkToReservableExecutor"),
                      YielderRemover=dict(ReservedYielder="first:Cuttable", ReservedYield=offer))
        farm = dict(BlockObject=dict(Coordinates=dict(X=60, Y=45, Z=5)))
        wheat = dict(BlockObject=dict(Coordinates=dict(X=59, Y=42, Z=5)))
        actors = {"worker": dict(Components=farmer), "farm": dict(Components=farm),
                  "first": dict(Template="Wheat", Components=wheat)}
        after = deepcopy(actors)
        after["next"] = after.pop("first")
        after["next"]["Components"]["BlockObject"]["Coordinates"]["X"] = 57
        worker = after["worker"]["Components"]
        worker["YielderRemover"]["ReservedYielder"] = "next:Cuttable"
        check_wheat_handoff(actors, after, 87355, dry=True)
        after["next"]["Components"]["LivingNaturalResource"] = dict(IsDead=True)
        with self.assertRaisesRegex(ValueError, "live wheat"):
            check_wheat_handoff(actors, after, 87355, dry=True)
        del worker["YielderRemover"]
        with self.assertRaisesRegex(ValueError, "claim or cargo"):
            check_wheat_handoff(actors, after, 87355, dry=False)
        del worker["GoodReserver"]
        check_wheat_handoff(actors, after, 87355, dry=False)
