from copy import deepcopy
import unittest

from harvest import check_spent, jobs


class InterruptedHarvest(unittest.TestCase):
    def setUp(self):
        offer = dict(Good="Log", Amount=2)
        self.before = {}
        for tree, x, y in (("oak", 82, 42), ("neighbor", 81, 43)):
            self.before[tree] = dict(BlockObject=dict(Coordinates=dict(X=x, Y=y, Z=5)))
            self.before[tree + "Worker"] = dict(
                YielderRemover=dict(ReservedYielder=tree + ":Cuttable", ReservedYield=offer),
                GoodReserver=dict(CapacityReservation=dict(GoodAmount=offer)),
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
