import json
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from zipfile import ZipFile

from bell_backup import crossing_water
from district import volunteer_buckets
from hill import (brigade_water, check_return_steps, check_released, check_return_duty, check_waiting, pollute,
                  recall_opening, verify_refill_route, verify_sprays)


def cloud(steps, *left):
    return str((steps << 12) | sum(count << (2 * i) for i, count in enumerate(left)))


def spray(remaining):
    states = (cloud(2, 2, 2), cloud(1, 2, 2), "0")
    return [dict(water=str(remaining), cloud=state, present="True") for state in states]


def observed(rows, events):
    samples = [dict(row, tick=str(step)) for step, row in enumerate(rows, 1)]
    lines = []
    for step, row in enumerate(samples, 1):
        lines.extend(f"HILL transfer=None water={level}" for level in events.get(step, ()))
        lines.append(f"HILL tick={step} water={row['water']} cloud={row['cloud']}")
    return "\n".join(lines), samples


RACK = "a" * 32
TANKS = [str(i) * 32 for i in range(4)]


def inventory(amount):
    return {"Storage": {"Goods": [{"Good": "Water", "Amount": amount}]}}


def district(bell_water, *carriers):
    bell = {"Inventory:Wildfire.BucketReturns": inventory(bell_water)}
    tank = {"Inventory:Stockpile": inventory(30)}
    worker = {"Wildfire.BorrowedReturn": {"Assigned": True}, "Inventory:Wildfire.WardenEquipment": inventory(1)}
    return [{"Id": RACK, "Template": "Wildfire.FireBell.Folktails", "Components": bell},
            *({"Id": name, "Template": "BeaverAdult", "Components": worker} for name in carriers),
            *({"Id": tank_id, "Template": "SmallTank.Folktails", "Components": tank} for tank_id in TANKS)]


class BrigadeWaterTest(TestCase):
    actor = "b" * 32
    tanks = [f"tank {tank} Open 30 30 -" for tank in TANKS]

    def openings(self, water):
        return [*self.tanks, f"tank {RACK} Open {water} {water} -"]

    def test_loaded_crossing_needs_a_real_return_even_if_final_stock_matches(self):
        with TemporaryDirectory() as directory:
            folder = Path(directory)
            marker = folder / "bell-watch"
            ledger = folder / "bell-water.txt"

            def replay(lines):
                ledger.write_text("\n".join(lines))
                return crossing_water(folder, district(0), district(1), allow_tank=False,
                                      loaded_workers={self.actor})

            load = [f"bucket {self.actor} Open 1 1 -", f"bucket {self.actor} None 0 0 -"]
            marker.write_text("stores")
            rows = [*self.openings(0), *load]
            flow = replay([*rows, f"tank {RACK} None 1 1 -"])
            self.assertEqual(flow.single_returns()[self.actor].tank, RACK)
            with self.assertRaisesRegex(ValueError, "immediate storage credit"):
                replay([*rows, f"tank {RACK} Produced 1 1 -"])
            old = [*self.tanks, *load]
            with self.assertRaisesRegex(ValueError, "saved stock"):
                replay(old)
            marker.write_text("unknown")
            with self.assertRaisesRegex(ValueError, "Unknown"):
                replay(old)
            marker.write_text("1")
            self.assertEqual(replay(old).uncredited_returns, 1)

    def test_crossing_checks_each_saved_store_and_carrier_before_the_final_return(self):
        with TemporaryDirectory() as directory:
            folder = Path(directory)
            (folder / "bell-watch").write_text("checkpoints")
            name = "fire-16330.timber"
            filled = [*self.openings(0), f"bucket {self.actor} Produced 1 1 -"]
            marker = f"checkpoint {name}"
            deposit = f"bucket {self.actor} None 0 0 -"
            credit = f"tank {RACK} None 1 1 -"

            def replay(entities, events=(marker, deposit, credit)):
                with ZipFile(folder / name, "w") as archive:
                    archive.writestr("world.json", json.dumps({"Entities": entities}))
                (folder / "bell-water.txt").write_text("\n".join([*filled, *events]))
                return crossing_water(folder, district(0), district(1), allow_tank=False, saves=[name])

            saved = district(0, self.actor)
            self.assertEqual(replay(saved).single_returns()[self.actor].tank, RACK)
            with self.assertRaisesRegex(ValueError, "carriers.*fire-16330"):
                replay(district(0, "c" * 32))
            unbound = district(0, self.actor)
            del unbound[1]["Components"]["Wildfire.BorrowedReturn"]
            with self.assertRaisesRegex(ValueError, "Unbound water"):
                replay(unbound)
            tank = district(0, self.actor)
            tank[1]["Components"]["Wildfire.BorrowedReturn"]["WardenTank"] = True
            with self.assertRaisesRegex(ValueError, "Warden tank"):
                replay(tank)
            shifted = district(1, self.actor)
            shifted[-1]["Components"]["Inventory:Stockpile"] = inventory(29)
            with self.assertRaisesRegex(ValueError, "stock.*fire-16330"):
                replay(shifted)
            for markers in ([], [marker, marker], ["checkpoint fire-16360.timber"]):
                with self.subTest(markers=markers), self.assertRaisesRegex(ValueError, "checkpoint"):
                    replay(saved, [*markers, deposit, credit])
            with self.assertRaisesRegex(ValueError, "transfer"):
                replay(district(0), [deposit, marker, credit])

    def test_same_volunteer_can_deposit_twice_but_needs_both_credits(self):
        trip = [f"bucket {self.actor} Produced 1 1 -", f"bucket {self.actor} None 0 0 -"]
        first, second = f"tank {RACK} None 1 1 -", f"tank {RACK} None 2 2 -"
        lines = [*self.openings(0), *trip, first, *trip, second]
        before, after = district(0), district(2)
        flow = brigade_water(lines, before, after, "hill-stores")
        self.assertEqual((flow.deposits[self.actor], flow.uncredited_returns), (2, 0))
        for credit in (first, second):
            changed = [line.replace("None", "Produced") if line == credit else line for line in lines]
            with self.subTest(credit=credit), self.assertRaisesRegex(ValueError, "immediate storage credit"):
                brigade_water(changed, before, after, "hill-stores")

    def test_only_archives_can_omit_the_bell_and_leave_a_return_unverified(self):
        lines = [*self.tanks, f"bucket {self.actor} Produced 1 1 -", f"bucket {self.actor} None 0 0 -"]
        before, after = district(0), district(1)
        self.assertEqual(brigade_water(lines, before, after, "dry-on").uncredited_returns, 1)
        for mode in ("hill-stores", "unknown"):
            with self.subTest(mode=mode), self.assertRaises(ValueError):
                brigade_water(lines, before, after, mode)

    def test_bell_cannot_supply_an_emergency_tank_pickup_even_above_half_capacity(self):
        lines = [*self.openings(3), f"tank {RACK} None 2 2 -", f"bucket {self.actor} None 1 1 {RACK}"]
        with self.assertRaisesRegex(ValueError, "emergency water"):
            brigade_water(lines, district(3), district(2), "hill-stores")


class HillsideTest(TestCase):
    def test_return_samples_must_cover_the_committed_clock_in_order(self):
        ticks = [16602, 16603, 16604]
        rows = [(16602, "a", "Idle", "True"), (16602, "b", "Returning", "True"),
                (16604, "b", "Idle", "False")]
        samples = list(map(str, ticks))
        check_return_steps(samples, ticks, rows, {"a", "b"})
        for changes in (rows[1:], [*rows, rows[-1]], rows[::-1],
                        [*rows, (16605, "a", "Idle", "True")],
                        [(16601, *rows[0][1:]), *rows[1:]], [(16603, *rows[0][1:]), rows[-1]]):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                check_return_steps(samples, ticks, changes, {"a", "b"})
        for defect in ([], ["16602", "16604"], ["16602", "16602", "16604"],
                       ["16602", "16604", "16603"], ["16602", "16603", "16604", "16605"]):
            with self.subTest(defect=defect), self.assertRaisesRegex(ValueError, "return observations"):
                check_return_steps(defect, ticks, rows, {"a", "b"})

    def test_only_the_assigned_operator_must_wait_walk_clear_and_deliver(self):
        samples = [dict(tick=str(i), actor="1", present=str(i != 2), water="0", cloud="0", waiting=str(i == 1))
                   for i in (1, 2, 3)]
        samples[-1]["cloud"] = cloud(2, 2)  # Spent the delivery immediately.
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

    def test_saved_bucket_can_be_waiting_or_walking_but_not_an_empty_walk_home(self):
        entities = district(1, "carrier")
        actor, = [row for row in entities if row["Id"] == "carrier"]
        c = actor["Components"]
        c["BehaviorManager"] = {"RunningExecutorId": "BorrowedDutyExecutor",
                                "RunningBehavior": "carrier:BorrowedDutyBehavior", "ReturnToBehavior": False}
        job = {"Phase": 3, "ReturnOnly": True, "WaterSortie": False}
        c["Wildfire.BorrowedDutyExecutor"] = job
        self.assertEqual(recall_opening(entities, settle=False)[0], {"carrier"})
        for invalid in (dict(Phase=4), dict(ReturnOnly=False, WaterSortie=True), dict(WaterSortie=True)):
            c["Wildfire.BorrowedDutyExecutor"] = dict(job, **invalid)
            with self.subTest(invalid=invalid), self.assertRaisesRegex(ValueError, "bucket"):
                recall_opening(entities, settle=False)
        c["Wildfire.BorrowedDutyExecutor"] = {"Phase": 6, "ReturnOnly": False, "WaterSortie": True}
        self.assertEqual(recall_opening(entities, settle=False)[0], {"carrier"})
        with self.assertRaisesRegex(ValueError, "bucket"):
            volunteer_buckets(entities, allow_delivery=False)
        c["Wildfire.BorrowedDutyExecutor"] = job
        c["Wildfire.BorrowedReturn"]["WardenTank"] = True
        with self.assertRaisesRegex(ValueError, "Warden"):
            recall_opening(entities, settle=False)

    def test_interrupted_return_keeps_the_assignment_but_releases_the_executor(self):
        waiting = (1, "carrier", "Idle", "True", "False", "True")
        walking = (2, "carrier", "Returning", "True", "True", "True")
        deposited = (5, "carrier", "Idle", "False", "False", "False")
        check_return_duty([waiting, walking, (3, *waiting[1:]), (4, *walking[1:]), deposited])
        for phase, loaded, owned in [("Idle", "True", "True"), ("Returning", "True", "False"),
                                     ("Idle", "False", "True")]:
            with self.subTest(phase=phase, loaded=loaded), self.assertRaisesRegex(ValueError, "executor"):
                check_return_duty([(1, "carrier", phase, loaded, owned, loaded)])
        with self.assertRaisesRegex(ValueError, "loaded"):
            check_return_duty([(1, "carrier", "FetchingWater", "True", "True", "True")])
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
        payments = {1: [3], 4: [2], 7: [1], 10: [0], 13: [4, 3]}
        self.assertEqual(verify_sprays(*observed(rows, payments)), (5, 4))
        for final in ([3], [4], [3, 4]):
            with self.subTest(final=final), self.assertRaisesRegex(ValueError, "inventory events"):
                verify_sprays(*observed(rows, payments | {13: final}))

    def test_same_stock_totals_cannot_hide_a_late_debit_or_other_inventory_activity(self):
        rows = spray(3)
        log, samples = observed(rows, {1: [3]})
        late, _ = observed(rows, {2: [3]})
        for changed in (late, log.replace("None", "Produced"),
                        log + "\nHILL transfer=None water=4", log + "\nHILL transfer=None water=x"):
            with self.subTest(log=changed), self.assertRaisesRegex(ValueError, "inventory events"):
                verify_sprays(changed, samples)

    def test_each_column_can_spend_one_droplet_but_cannot_move_it_or_create_more(self):
        rows = spray(3)
        rows[1]["cloud"] = cloud(1, 1, 2)
        self.assertEqual(verify_sprays(*observed(rows, {1: [3]})), (1, 0))
        for first, second in (
            (cloud(2), cloud(1)),                  # No exposed path.
            (cloud(2, 3), cloud(1, 2)),            # Overpaid path.
            (cloud(2, 1), cloud(1, 2)),            # Created one.
            (cloud(2, 2), cloud(1, 0)),            # Spent two.
            (cloud(2, 1, 2), cloud(1, 2, 1)),      # Moved one.
            (cloud(2, 1), cloud(1, 1, 0, 0, 0, 0, 1)),  # Last path was blocked.
        ):
            with self.subTest(first=first, second=second), self.assertRaisesRegex(ValueError, "droplet"):
                rows[0]["cloud"], rows[1]["cloud"] = first, second
                verify_sprays(*observed(rows, {1: [3]}))

    def test_last_droplet_can_be_spent_before_expiry_but_none_can_survive_it(self):
        rows = spray(3)
        rows[0]["cloud"], rows[1]["cloud"] = cloud(2, 1), cloud(1)
        self.assertEqual(verify_sprays(*observed(rows, {1: [3]})), (1, 0))
        rows[1]["cloud"] = cloud(1, 1)
        rows[2]["cloud"] = cloud(0, 1)
        with self.assertRaisesRegex(ValueError, "Expired"):
            verify_sprays(*observed(rows, {1: [3]}))

    def test_a_paid_cloud_can_outlast_the_operator_but_cannot_overlap(self):
        rows = spray(3)
        rows[1]["present"] = "False"
        self.assertEqual(verify_sprays(*observed(rows, {1: [3]})), (1, 0))
        overlap = rows[:2] + spray(2)
        with self.assertRaisesRegex(ValueError, "overlapping"):
            verify_sprays(*observed(overlap, {1: [3], 3: [2]}))
        rows[0]["present"] = "False"
        with self.assertRaisesRegex(ValueError, "Unstaffed"):
            verify_sprays(*observed(rows, {1: [3]}))

    def test_no_free_spray_or_top_up_while_holding_water(self):
        rows = spray(4)
        with self.assertRaisesRegex(ValueError, "Unexpected transfer"):
            verify_sprays(*observed(rows, {}))
        idle = [dict(water="4", cloud="0", present="True")]
        with self.assertRaisesRegex(ValueError, "inventory events"):
            verify_sprays(*observed(idle, {1: [3]}))
