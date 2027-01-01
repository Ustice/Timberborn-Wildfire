import unittest

from bell_water import StorageCredit, WaterCheckpoint, audit_water
from district import water_trips
from bell_filter_reload import check_replacements
from bell_backup import check_filters, closed_crew

TANK = "1" * 32
WORKER = "2" * 32
START = f"tank {TANK} Open 16 16 -"
DEBIT = f"tank {TANK} None 15 15 -"
FILL = f"bucket {WORKER} None 1 1 {TANK}"
SHORE = f"bucket {WORKER} Produced 1 1 -"
THROW = f"bucket {WORKER} Consumed 0 0 -"
EMPTY = f"bucket {WORKER} None 0 0 -"
CREDIT = f"tank {TANK} None 17 17 -"
OUTBOUND = (1, WORKER, "ApproachingFire", "True", "True", "True", "-", "-", "Inactive")
RELEASED = (2, WORKER, "Idle", "False", "False", "False", "-", "target_unusable", "Inactive")


def follow(*events, allow=True, end=15):
    return audit_water([START, *events], {TANK: 16}, {TANK: end}, allow_tank=allow)


class BellWaterTests(unittest.TestCase):
    def test_tank_pickup_cannot_use_a_debit_before_the_save(self):
        save = WaterCheckpoint("fire-16330.timber", {TANK: 15}, set())
        with self.assertRaisesRegex(ValueError, "matching one-unit tank debit"):
            audit_water([START, DEBIT, f"checkpoint {save.name}", FILL, THROW],
                        {TANK: 16}, {TANK: 15}, allow_tank=True, checkpoints=[save])

    def test_saved_bucket_at_the_throwing_stop_does_not_need_a_second_fill(self):
        opening = f"bucket {WORKER} Open 1 1 -"
        flow = audit_water([opening, THROW], {}, {}, allow_tank=False, loaded_workers={WORKER})
        waiting = (1, WORKER, "AwaitingApplication", "True", "True", "True", "-", "-", "Inactive")
        applied = (2, WORKER, "Returning", "False", "True", "False", "34,23,4", "-", "Inactive")
        self.assertEqual(water_trips([waiting, applied], [], ignition=0, flow=flow), [(2, "34,23,4")])
        self.assertFalse(flow.pickups)
        with self.assertRaisesRegex(ValueError, "Unobserved pickup"):
            water_trips([waiting, applied], [], ignition=0)

    def test_recall_tracks_the_actual_store_even_if_another_tank_refills(self):
        bell = "3" * 32
        rows = [START, f"tank {bell} Open 0 0 -", f"bucket {WORKER} Open 1 1 -",
                EMPTY, f"tank {bell} None 1 1 -", CREDIT]
        flow = audit_water(rows, {TANK: 16, bell: 0}, {TANK: 17, bell: 1},
                           allow_tank=False, loaded_workers={WORKER})
        self.assertEqual(flow.single_returns(), {WORKER: StorageCredit(bell, 0, 1)})

    def test_recall_requires_one_immediate_credit_per_carrier(self):
        for receipt, final in [([], 16), ([CREDIT.replace("17", "18")], 18),
                               ([CREDIT.replace("None", "Produced")], 17),
                               ([DEBIT, START.replace("Open", "None")], 16)]:
            flow = follow(SHORE, EMPTY, *receipt, end=final)
            with self.subTest(receipt=receipt), self.assertRaisesRegex(ValueError, "credit"):
                flow.single_returns()
        # The same worker may deposit twice during ordinary duty, never on recall.
        twice = follow(SHORE, EMPTY, CREDIT, SHORE, EMPTY, CREDIT.replace("17", "18"), end=18)
        with self.assertRaisesRegex(ValueError, "Repeated"):
            twice.single_returns()

    def test_short_cancelled_trip_needs_matching_storage_credit(self):
        rows = [OUTBOUND, RELEASED]
        flow = follow(SHORE, EMPTY, CREDIT, end=17)
        self.assertEqual(water_trips(rows, [], flow=flow), [])
        with self.assertRaisesRegex(ValueError, "Lost a bucket"):
            water_trips(rows, [])
        for receipt in [[], [DEBIT], [CREDIT.replace("None", "Produced")],
                        [CREDIT.replace("17", "18")], [DEBIT, START.replace("Open", "None")]]:
            closing = int(receipt[-1].split()[3]) if receipt else 16
            flow = follow(SHORE, EMPTY, *receipt, end=closing)
            with self.subTest(receipt=receipt), self.assertRaisesRegex(ValueError, "Lost a bucket"):
                water_trips(rows, [], flow=flow)

    def test_receipt_cannot_cover_another_trip_or_an_invalid_release(self):
        flow = follow(SHORE, EMPTY, CREDIT, SHORE, EMPTY, end=17)
        rows = [OUTBOUND, RELEASED, (3, *OUTBOUND[1:]), (4, *RELEASED[1:])]
        with self.assertRaisesRegex(ValueError, "Lost a bucket"):
            water_trips(rows, [], flow=flow)
        flow = follow(SHORE, EMPTY, CREDIT, end=17)
        for index, value in [(2, "Returning"), (4, "True"), (5, "True"), (7, "-")]:
            bad = list(RELEASED)
            bad[index] = value
            with self.subTest(index=index), self.assertRaises(ValueError):
                water_trips([OUTBOUND, bad], [], flow=flow)

    def test_other_workers_credit_does_not_prove_short_return(self):
        other = "3" * 32
        flow = follow(SHORE, SHORE.replace(WORKER, other), EMPTY, EMPTY.replace(WORKER, other),
                      CREDIT, end=17)
        rows = [OUTBOUND, (1, other, *OUTBOUND[2:]), RELEASED,
                (2, other, "Returning", *OUTBOUND[3:]), (3, other, *RELEASED[2:])]
        with self.assertRaisesRegex(ValueError, "Lost a bucket"):
            water_trips(rows, [], flow=flow)

    def test_shore_delay_needs_the_same_volunteer_and_no_early_credit(self):
        def row(age, phase, loaded="False", reason="-", worker=WORKER):
            return (16320+age, worker, phase, loaded, "True", "True", "-", reason, "Inactive")

        start = row(2, "FetchingWater")
        cancel = row(11, "Returning", reason="return_unavailable")
        retry = row(24, "FetchingWater")
        check_filters([start, cancel, retry], {WORKER: 4})
        early = row(10, "Returning", reason="return_unavailable")
        check_filters([start, early, retry], {WORKER: 3})
        check_filters([start, row(10, "AwaitingCredit"), cancel, retry], {WORKER: 5})
        with self.assertRaisesRegex(ValueError, "wrong volunteer phase"):
            check_filters([start, early, retry], {WORKER: 4})
        with self.assertRaisesRegex(ValueError, "before storage"):
            check_filters([start, row(10, "ApproachingFire", "True"), cancel, retry], {WORKER: 4})
        with self.assertRaisesRegex(ValueError, "volunteered again"):
            check_filters([start, cancel, row(24, "FetchingWater", worker="other")], {WORKER: 4})

    def test_open_bell_does_not_exempt_a_tank_bound_volunteer(self):
        helper = "3" * 32

        def row(step, actor, phase, loaded="False", reason="-"):
            return (16320+step, actor, phase, loaded, "True", "True", "-", reason, "Inactive")

        trips = [
            row(1, WORKER, "FetchingWater"),
            row(5, helper, "FetchingWater"),
            row(9, WORKER, "Returning", reason="return_unavailable"),
            row(15, helper, "ApproachingFire", "True"),
            row(24, WORKER, "FetchingWater"),
        ]
        phases = {WORKER: 3, helper: 4}
        check_filters(trips, phases, {helper})
        with self.assertRaisesRegex(ValueError, "before storage"):
            check_filters(trips, phases)
        with self.assertRaisesRegex(ValueError, "before storage"):
            check_filters(trips[:3] + [row(15, WORKER, "ApproachingFire", "True")] + trips[3:], phases, {helper})
        with self.assertRaisesRegex(ValueError, "before storage"):
            check_filters(trips[:2] + [row(8, helper, "ApproachingFire", "True")] + trips[2:], phases, {helper})
        with self.assertRaisesRegex(ValueError, "volunteered again"):
            check_filters(trips[:-1] + [row(22, helper, "FetchingWater")], phases, {helper})

    def test_filter_checkpoint_requires_the_actual_bell_return_inventory(self):
        binding = {"Assigned": True, "Destination": "bell:Wildfire.BucketReturns"}
        trip = {"WaterSortie": True, "Phase": 4, "Intake": "pond", "Bell": "bell"}
        manager = {"RunningBehavior": WORKER + ":BorrowedDutyBehavior",
                   "RunningExecutorId": "BorrowedDutyExecutor", "ReturnToBehavior": False}
        worker = {"Wildfire.BorrowedDutyExecutor": trip, "Wildfire.BorrowedReturn": binding, "BehaviorManager": manager}
        entities = [
            {"Id": "bell", "Template": "Wildfire.FireBell.Folktails", "Components": {}},
            {"Id": WORKER, "Template": "BeaverAdult", "Components": worker},
            *({"Id": str(i), "Template": "SmallTank.Folktails", "Components": {}} for i in range(4)),
        ]
        self.assertEqual(closed_crew(entities)[1], {WORKER})
        start = (16333, WORKER, "FetchingWater", "False", "True", "True")
        check_replacements([start], {}, set(), entities)
        with self.assertRaisesRegex(ValueError, "Early bucket"):
            check_replacements([start, (16334, WORKER, "ApproachingFire", "True", "True", "True")], {}, set(), entities)
        binding["Destination"] = "0:Stockpile"
        self.assertFalse(closed_crew(entities)[1])
        with self.assertRaisesRegex(ValueError, "Replacement"):
            check_replacements([start], {}, set(), entities)
        binding["Destination"] = "other:Wildfire.BucketReturns"
        with self.assertRaisesRegex(ValueError, "Unknown volunteer"):
            closed_crew(entities)
        binding["Destination"] = "bell:Wildfire.BucketReturns"
        trip["Intake"] = None
        with self.assertRaisesRegex(ValueError, "matching shore"):
            closed_crew(entities)

    def test_large_tank_keeps_half_unreserved_after_a_real_bucket_debit(self):
        def pickup(free):
            rows = [f"tank {TANK} Open 620 {free+1} -", f"tank {TANK} None 619 {free} -", FILL, THROW]
            return audit_water(rows, {TANK: 620}, {TANK: 619}, allow_tank=True, capacities={TANK: 1200})

        self.assertEqual(pickup(600).tank_throws, 1)
        with self.assertRaisesRegex(ValueError, "protected"):
            pickup(599)

    def test_district_water_changes_are_distinct_from_bucket_costs(self):
        result = follow(DEBIT, SHORE, THROW, allow=False)
        self.assertEqual(result.pickups, [(WORKER, "-")])
        self.assertEqual(result.throws, {WORKER: 1})
        self.assertFalse(result.carried)

    def test_a_loaded_return_can_wait_for_a_depot(self):
        self.assertEqual(follow(DEBIT, FILL).carried, {WORKER: TANK})
        result = follow(DEBIT, FILL, f"bucket {WORKER} None 0 0 -", f"tank {TANK} None 16 16 -", end=16)
        self.assertFalse(result.carried or result.throws)
        self.assertEqual(result.deposits, {WORKER: 1})

    def test_no_phantom_or_unpaid_water(self):
        for events in [(THROW,), (FILL,), (DEBIT, FILL, FILL), (DEBIT, SHORE, THROW, FILL),
                       (DEBIT, FILL, THROW, THROW), (DEBIT, FILL.replace(TANK, "3" * 32)),
                       (f"tank {TANK} None 15 14 -", FILL), (f"tank {TANK} None 14 14 -", FILL)]:
            with self.subTest(events=events), self.assertRaises(ValueError):
                follow(*events)
        with self.assertRaisesRegex(ValueError, "permission"):
            follow(DEBIT, FILL, allow=False)
        with self.assertRaisesRegex(ValueError, "saved stock"):
            follow(DEBIT, FILL, end=16)

    def test_two_water_sources_on_the_same_worker(self):
        deposit = f"bucket {WORKER} None 0 0 -"
        result = follow(DEBIT, FILL, THROW, SHORE, deposit)
        self.assertEqual((result.tank_throws, result.tank_returns), (1, 0))
        result = follow(SHORE, THROW, DEBIT, FILL, deposit)
        self.assertEqual((result.tank_throws, result.tank_returns), (0, 1))
