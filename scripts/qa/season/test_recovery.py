import unittest

from recovery import check_delivery, check_return, treatment_bed


class WardenRecoveryTests(unittest.TestCase):
    def setUp(self):
        self.rows = [dict(tick=i, stage="reload", id="worker", points=points, critical=str(points < 0), recovery=phase,
                          phase="Idle", assigned=False, equipment=f"{stock},0,0")
                     for i, (points, phase, stock) in enumerate([
                         (-.1, "Idle", 1), (0, "Idle", 1), (0, "Returning", 1), (0, "Idle", 0)])]
        self.credit = "wildfire_water_return resident=worker destination=SmallTank.IronTeeth units=1 before=7 after=8"

    def log(self, *credits, at=3, rows=None):
        rows = self.rows if rows is None else rows
        lines = ["WARDEN_INJURY " + " ".join(f"{k}={v}" for k, v in row.items()) for row in rows]
        lines[at:at] = credits
        return "\n".join(lines)

    def test_treatment_requires_the_bed_owner_active_effect_and_physical_presence(self):
        manager = dict(RunningBehavior="bed:AttractionNeedBehavior", RunningExecutorId="ApplyEffectExecutor")
        position = dict(X=47.7, Y=16, Z=71.5)
        bed = dict(Template="MedicalBed.IronTeeth", Components=dict(
            BlockObject=dict(Coordinates=dict(X=47, Y=71, Z=16))))
        actor = dict(Components=dict(BehaviorManager=manager, Character=dict(Position=position)))
        world = dict(worker=actor, bed=bed)
        self.assertEqual(treatment_bed(world, "worker"), "bed")
        for target, key, value in [(manager, "RunningBehavior", "worker:SleepNeedBehavior"),
                                   (manager, "RunningExecutorId", "WalkToPositionExecutor"),
                                   (position, "Y", 17), (bed, "Template", "Lodge.Folktails")]:
            original = target[key]
            target[key] = value
            with self.subTest(field=key), self.assertRaises(ValueError):
                treatment_bed(world, "worker")
            target[key] = original

    def test_retains_charge_through_injury_and_returns_afterward(self):
        check_return(self.log(self.credit), "worker", range(4))

    def test_only_the_native_tank_walk_protects_the_former_warden(self):
        rows = [row | dict(owner="Borrowed" if i == 2 else "Other", gear=i == 2)
                for i, row in enumerate(self.rows)]
        check_return(self.log(self.credit, rows=rows), "worker", range(4))
        for i, change in [(0, dict(gear=True)), (1, dict(gear=True)), (2, dict(gear=False)),
                          (2, dict(owner="Other", gear=False)), (2, dict(owner="Station")),
                          (3, dict(gear=True)), (3, dict(recovery="Returning", owner="Borrowed", gear=True))]:
            changed = rows.copy()
            changed[i] = rows[i] | change
            with self.subTest(index=i, change=change), self.assertRaises(ValueError):
                check_return(self.log(self.credit, rows=changed), "worker", range(4))

    def test_rejects_unverified_duplicate_or_foreign_delivery(self):
        credit = self.credit
        for receipts in ((), (credit, credit), (credit, "wildfire_water_return incomplete"),
                         (credit.replace("worker", "other"),), (credit.replace("units=1", "units=2"),),
                         (credit.replace("after=8", "after=7"),), (credit.replace("before=7", "before=6"),)):
            with self.subTest(receipts=receipts), self.assertRaises(ValueError):
                check_return(self.log(*receipts), "worker", range(4))

    def test_credit_must_fall_between_last_loaded_and_first_empty_observations(self):
        for index in (0, 1, 2, 4):
            with self.subTest(index=index), self.assertRaises(ValueError):
                check_return(self.log(self.credit, at=index), "worker", range(4))

    def test_loaded_return_is_for_a_former_warden(self):
        for i in (0, 1, 2):
            rows = self.rows.copy()
            rows[i] = rows[i] | {"assigned": True}
            with self.subTest(i=i), self.assertRaisesRegex(ValueError, "station"):
                check_return(self.log(self.credit, rows=rows), "worker", range(4))

        self.rows[3]["assigned"] = True  # Rehiring after delivery is fine.
        check_return(self.log(self.credit), "worker", range(4))

    def test_protects_recovery_and_requires_a_walk_with_water(self):
        for i, change in [(0, dict(recovery="Returning")), (1, dict(equipment="0,0,0")),
                          (2, dict(recovery="Idle")), (2, dict(critical="True")),
                          (2, dict(phase="Applying")), (3, dict(equipment="1,0,0"))]:
            rows = self.rows.copy()
            rows[i] = rows[i] | change
            with self.subTest(i=i, change=change), self.assertRaises(ValueError):
                check_return(self.log(self.credit, rows=rows), "worker", range(4))

    def test_district_stock_must_confirm_the_same_return_amid_other_hauling(self):
        small, medium = "SmallTank.IronTeeth", "MediumTank.IronTeeth"
        actor, tank, other = "a" * 32, "1" * 32, "2" * 32

        def district(amount, remaining):
            def store(key, name, water):
                goods = [{"Good": "Water", "Amount": water}]
                components = {"Inventory:Stockpile": {"Storage": {"Goods": goods}}} if water else {}
                return dict(Id=key, Template=name, Components=components)
            return [store(tank, small, amount), store(other, medium, remaining)]

        lines = [f"tank {tank} Open 0 0 -", f"tank {other} Open 90 90 -", f"bucket {actor} Open 1 1 -",
                 f"bucket {actor} None 0 0 -", f"tank {tank} None 1 1 -", f"tank {other} None 89 89 -"]
        opening, closing = district(0, 90), district(1, 89)
        check_delivery(lines, opening, closing, actor, (small, 1))
        for ledger, final, claim in [
                (lines, closing, (medium, 1)),
                (lines, closing, (small, 2)),
                (lines, district(1, 90), (small, 1)),
                (lines[:-2] + lines[-2:][::-1], closing, (small, 1)),
                (lines[1:], closing, (small, 1))]:
            with self.subTest(ledger=ledger, claim=claim), self.assertRaises(ValueError):
                check_delivery(ledger, opening, final, actor, claim)
