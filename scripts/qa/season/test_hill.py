from unittest import TestCase

from hill import (check_return_steps, check_released, check_return_duty, check_waiting, pollute, recall_opening,
                  verify_refill_route, verify_sprays)


def spray(remaining):
    return [dict(water=str(remaining), cloud=str(age << 12), present="True") for age in (2, 1, 0)]


def transfers(*levels):
    return "\n".join(f"HILL transfer=None water={n}" for n in levels)


def district(bell_water, *carriers):
    def inventory(amount):
        return {"Storage": {"Goods": [{"Good": "Water", "Amount": amount}]}}

    bell = {"Inventory:Wildfire.BucketReturns": inventory(bell_water)}
    tank = {"Inventory:Stockpile": inventory(30)}
    worker = {"Wildfire.BorrowedReturn": {"Assigned": True}, "Inventory:Wildfire.WardenEquipment": inventory(1)}
    return [{"Id": "bell", "Template": "Wildfire.FireBell.Folktails", "Components": bell},
            *({"Id": name, "Template": "BeaverAdult", "Components": worker} for name in carriers),
            *({"Id": str(i), "Template": "SmallTank.Folktails", "Components": tank} for i in range(4))]


class HillsideTest(TestCase):
    def test_return_samples_must_cover_the_committed_clock_in_order(self):
        ticks = [16602, 16603, 16604]
        check_return_steps(["16602", "16603", "16604"], ticks)
        for defect in ([], ["16602", "16604"], ["16602", "16602", "16604"],
                       ["16602", "16604", "16603"], ["16602", "16603", "16604", "16605"]):
            with self.subTest(defect=defect), self.assertRaisesRegex(ValueError, "return observations"):
                check_return_steps(defect, ticks)

    def test_only_the_assigned_operator_must_wait_walk_clear_and_deliver(self):
        samples = [dict(tick=str(i), actor="1", present=str(i != 2), water="0", cloud="0", waiting=str(i == 1))
                   for i in (1, 2, 3)]
        samples[-1]["cloud"] = str(2 << 12)  # Spent the delivery immediately.
        rows = ["1\t1\t-\tAbsent\t-\t-\tWork\t-",
                "2\t0\t5,3,4\tHeat\t-\t-\tCarryRootBehavior\tWalk",
                "2\t1\t3,3,4\tClear\t-\t-\tCarryRootBehavior\tWalk",
                "3\t1\t-\tAbsent\t-\t-\tWork\t-"]
        self.assertEqual(verify_refill_route(samples, rows), dict(wait=1, departure=2, delivered=3, clear_samples=1))
        with self.assertRaisesRegex(ValueError, "operator traffic"):
            verify_refill_route(samples, rows[:-1])
        with self.assertRaisesRegex(ValueError, "crossed a hazard"):
            verify_refill_route(samples, [r.replace("Clear", "Flames") for r in rows])
        for index, change in ((0, dict(waiting="False")), (1, dict(actor="0")),
                              (2, dict(waiting="True")), (2, dict(cloud="0"))):
            altered = samples.copy()
            altered[index] = dict(samples[index], **change)
            with self.assertRaises(ValueError):
                verify_refill_route(altered, rows)

    def test_recall_needs_space_and_settlement_needs_a_full_bell(self):
        partial = district(1, "first", "second")
        full = district(3, "first", "second")
        self.assertEqual(recall_opening(partial, settle=False)[0], {"first", "second"})
        self.assertEqual(recall_opening(full, settle=True)[0], {"first", "second"})
        self.assertEqual(recall_opening(district(3, "last"), settle=True)[0], {"last"})
        with self.assertRaisesRegex(ValueError, "space at the bell"):
            recall_opening(full, settle=False)
        with self.assertRaisesRegex(ValueError, "full bell"):
            recall_opening(partial, settle=True)
        with self.assertRaisesRegex(ValueError, "unused water"):
            recall_opening(district(3), settle=True)

    def test_interrupted_return_keeps_the_assignment_but_releases_the_executor(self):
        waiting = (1, "carrier", "Idle", "True", "False", "True")
        walking = (2, "carrier", "Returning", "True", "True", "True")
        deposited = (5, "carrier", "Idle", "False", "False", "False")
        check_return_duty([waiting, walking, (3, *waiting[1:]), (4, *walking[1:]), deposited])
        for phase, loaded, owned in [("Idle", "True", "True"), ("Returning", "True", "False"),
                                     ("Idle", "False", "True")]:
            with self.subTest(phase=phase, loaded=loaded), self.assertRaisesRegex(ValueError, "executor"):
                check_return_duty([(1, "carrier", phase, loaded, owned, loaded)])
        with self.assertRaisesRegex(ValueError, "assignment"):
            check_return_duty([(1, "carrier", "Idle", "True", "False", "False")])

    def test_only_credited_workers_must_be_free_of_brigade_duty_in_the_save(self):
        active = {"Wildfire.BorrowedDutyExecutor": {"Phase": "Returning"}, "BehaviorManager": {
            "RunningExecutorId": "BorrowedDutyExecutor", "RunningBehavior": "a-b:BorrowedDutyBehavior",
            "ReturnToBehavior": False}}
        workers = [{"Id": "a-b", "Template": "BeaverAdult", "Components": active},
                   {"Id": "c-d", "Template": "BeaverAdult", "Components": {}}]
        check_released({"cd"}, workers)
        with self.assertRaisesRegex(ValueError, "kept the brigade executor"):
            check_released({"ab", "cd"}, workers)
        with self.assertRaisesRegex(ValueError, "Missing recalled worker"):
            check_released({"ef"}, workers)

    def test_only_the_excess_can_wait_for_storage(self):
        for workers, space in [(4, 3), (5, 2)]:
            waiting = workers - space
            check_waiting(waiting, recalled=workers, free_at_bell=space, stores_full=True, settle=False)
            with self.assertRaisesRegex(ValueError, "in transit"):
                check_waiting(waiting + 1, recalled=workers, free_at_bell=space, stores_full=True, settle=False)
            with self.assertRaisesRegex(ValueError, "in transit"):
                check_waiting(waiting, recalled=workers, free_at_bell=space, stores_full=False, settle=False)

    def test_every_remaining_carrier_must_deposit_on_reload(self):
        check_waiting(0, recalled=2, free_at_bell=0, stores_full=True, settle=True)
        with self.assertRaisesRegex(ValueError, "in transit"):
            check_waiting(1, recalled=2, free_at_bell=0, stores_full=True, settle=True)

    def test_lost_bank_fixture_changes_only_clean_wet_columns(self):
        header = b'{"WaterColumns":{"Array":"'
        trailer = b'"},"FirePhaseTicks":2}'
        data = header + b'0 1:0:0:2:1 0:0:0:3:0 3:0.42:0:4:3' + trailer
        self.assertEqual(pollute(data), header + b'0 1:0.2:0:2:1 0:0:0:3:0 3:0.42:0:4:3' + trailer)

    def test_refill_and_first_spray_can_share_a_step_but_need_both_receipts(self):
        rows = spray(3) + spray(2) + spray(1) + spray(0) + spray(3)
        self.assertEqual(verify_sprays(transfers(3, 2, 1, 0, 4, 3), rows), (5, 4))
        for ledger in (transfers(3, 2, 1, 0, 3), transfers(3, 2, 1, 0, 4)):
            with self.assertRaisesRegex(ValueError, "inventory events"):
                verify_sprays(ledger, rows)

    def test_a_paid_cloud_can_outlast_the_operator_but_cannot_overlap(self):
        rows = spray(3)
        rows[1]["present"] = "False"
        self.assertEqual(verify_sprays(transfers(3), rows), (1, 0))
        with self.assertRaisesRegex(ValueError, "overlapping"):
            verify_sprays(transfers(3, 2), rows[:2] + spray(2))
        rows[0]["present"] = "False"
        with self.assertRaisesRegex(ValueError, "Unstaffed"):
            verify_sprays(transfers(3), rows)

    def test_no_free_spray_or_top_up_while_holding_water(self):
        with self.assertRaisesRegex(ValueError, "Unexpected transfer"):
            verify_sprays("", spray(4))
        with self.assertRaisesRegex(ValueError, "inventory events"):
            verify_sprays(transfers(3), [dict(water="4", cloud="0", present="True")])
