"""A second pack receives an existing bucket, with no second withdrawal."""
import unittest
from dataclasses import replace

from bell_lift import verify_loaded_relay
from bell_water import Handoff, audit_water, check_buckets
from district import saved_buckets, water_trips

TANK, LOWER, UPPER = "1" * 32, "2" * 32, "3" * 32
PASS = Handoff(16, LOWER, UPPER)
FILL = f"bucket {LOWER} Produced 1 1 -"
GIVE = f"bucket {LOWER} None 0 0 -"
TAKE = f"bucket {UPPER} None 1 1 -"
THROW = f"bucket {UPPER} Consumed 0 0 -"


def duty(step, actor, phase, *, full=False, bound=True, applied="-"):
    return str(step), actor, phase, str(full), "True", str(bound), applied, "-", "Inactive"


def duty_manager(actor):
    return {"RunningBehavior": actor + ":BorrowedDutyBehavior",
            "RunningExecutorId": "BorrowedDutyExecutor", "ReturnToBehavior": False}


CARRIER = duty(8, LOWER, "ApproachingFire", full=True)
WAIT = duty(8, UPPER, "AtPoint")
HOME = duty(16, LOWER, "Returning", bound=False)
RECEIVE = duty(16, UPPER, "ApproachingFire", full=True)
APPLY = duty(18, UPPER, "Returning", bound=False, applied="34,23,4")


class BellHandoffTests(unittest.TestCase):
    def test_one_shore_bucket_even_when_receiver_observed_first(self):
        flow = audit_water([FILL, GIVE, TAKE, THROW], {}, {}, allow_tank=False, handoffs=[PASS])
        self.assertEqual(flow.pickups, [(LOWER, "-")])
        self.assertFalse(flow.carried or flow.deposits)
        self.assertEqual(flow.throws, {UPPER: 1})
        for pair in [(HOME, RECEIVE), (RECEIVE, HOME)]:
            rows = [CARRIER, WAIT, *pair, APPLY]
            pours = water_trips(rows, [], ignition=0, handoffs=flow.handoffs)
            self.assertEqual(pours, [(18, "34,23,4")])
            check_buckets(flow, rows, pours)

    def test_checkpoint_requires_the_workers_own_running_duty(self):
        manager = duty_manager(UPPER)
        components = {"BehaviorManager": manager, "Wildfire.BorrowedDutyExecutor": {"Phase": 4},
                      "Wildfire.BorrowedReturn": {"Assigned": True}}
        entity = {"Id": UPPER, "Components": components}
        self.assertEqual(saved_buckets([entity]), set())
        for change in ({"RunningBehavior": LOWER + ":BorrowedDutyBehavior"},
                       {"RunningBehavior": "workplace:WaitInsideIdlyWorkplaceBehavior"},
                       {"RunningExecutorId": "WaitExecutor"}, {"ReturnToBehavior": True}):
            with self.subTest(change=change), self.assertRaisesRegex(ValueError, "duty"):
                components["BehaviorManager"] = {**manager, **change}
                saved_buckets([entity])
        with self.assertRaisesRegex(ValueError, "duty"):
            saved_buckets([{"Id": UPPER, "Components": {"BehaviorManager": manager}}])

    def test_recalled_receiver_without_water_must_release_the_return_plan(self):
        idle = ("19", UPPER, "Idle", "False", "False", "True", "-", "-", "Inactive")
        with self.assertRaisesRegex(ValueError, "Idle volunteer"):
            water_trips([WAIT, idle], [])
        saved = {"Id": UPPER, "Components": {"Wildfire.BorrowedReturn": {"Assigned": True}}}
        with self.assertRaisesRegex(ValueError, "Idle volunteer"):
            water_trips([], [saved])

    def test_return_plan_survives_a_waiting_receiver_and_an_idle_full_pack(self):
        waiting = {"Id": UPPER, "Components": {
            "BehaviorManager": duty_manager(UPPER),
            "Wildfire.BorrowedDutyExecutor": {"Phase": 2}, "Wildfire.BorrowedReturn": {"Assigned": True}}}
        full = {"Id": LOWER, "Components": {
            "BehaviorManager": {"RunningBehavior": "workplace:WaitInsideIdlyWorkplaceBehavior",
                                "RunningExecutorId": "WaitExecutor", "ReturnToBehavior": False},
            "Wildfire.BorrowedReturn": {"Assigned": True},
            "Inventory:Wildfire.WardenEquipment": {"Storage": {"Goods": [{"Good": "Water", "Amount": 1}]}}}}
        held = ("19", LOWER, "Idle", "True", "False", "True", "-", "-", "Inactive")
        self.assertEqual(water_trips([CARRIER, WAIT, held], [waiting, full], ignition=0), [])

    def test_preserve_drinking_water_origin_after_transfer(self):
        events = [f"tank {TANK} Open 16 16 -", f"tank {TANK} None 15 15 -",
                  f"bucket {LOWER} None 1 1 {TANK}", GIVE, TAKE]
        for exit_event, counts in [(THROW, (1, 0)), (f"bucket {UPPER} None 0 0 -", (0, 1))]:
            flow = audit_water([*events, exit_event], {TANK: 16}, {TANK: 15}, allow_tank=True, handoffs=[PASS])
            self.assertEqual((flow.tank_throws, flow.tank_returns), counts)

    def test_no_implicit_pass_or_missing_stock_event(self):
        with self.assertRaisesRegex(ValueError, "natural water credit"):
            audit_water([FILL, GIVE, TAKE], {}, {}, allow_tank=False)
        for lines in ([FILL, GIVE], [FILL, TAKE], [FILL, GIVE, FILL, TAKE],
                      [FILL, GIVE, TAKE.replace("1 1", "1 0")], [FILL, FILL.replace(LOWER, UPPER), GIVE, TAKE]):
            with self.subTest(lines=lines), self.assertRaises(ValueError):
                audit_water(lines, {}, {}, allow_tank=False, handoffs=[PASS])

    def test_same_actor_cannot_send_and_receive_in_one_step(self):
        with self.assertRaisesRegex(ValueError, "partners"):
            Handoff(16, LOWER, LOWER)
        with self.assertRaisesRegex(ValueError, "Repeated actor"):
            water_trips([], [], handoffs=[PASS, Handoff(16, UPPER, LOWER)])

    def test_both_sides_must_change_ownership_in_the_declared_step(self):
        late = duty(17, UPPER, "ApproachingFire", full=True)
        unbound = duty(8, UPPER, "AtPoint", bound=False)
        for rows in ([CARRIER, WAIT, HOME, late, APPLY], [CARRIER, HOME, RECEIVE, APPLY],
                     [CARRIER, unbound, HOME, RECEIVE, APPLY],
                     [CARRIER, WAIT, RECEIVE, APPLY], [CARRIER, WAIT, HOME]):
            with self.subTest(rows=rows), self.assertRaises(ValueError):
                water_trips(rows, [], ignition=0, handoffs=[PASS])

    def test_two_buckets_cannot_trade_outcomes_in_the_same_worker_history(self):
        # Counts alone match even when the volunteer returns the passed bucket
        # and throws the next one instead of the other way round.
        refill = FILL.replace(LOWER, UPPER)
        deposit = GIVE.replace(LOWER, UPPER)
        rows = [CARRIER, WAIT, HOME, RECEIVE, APPLY,
                duty(23, UPPER, "ApproachingFire", full=True),
                duty(26, UPPER, "Returning", full=True),
                duty(31, UPPER, "Idle", bound=False)]
        pours = water_trips(rows, [], ignition=0, handoffs=[PASS])
        def match(first, second):
            flow = audit_water([FILL, GIVE, TAKE, first, refill, second], {}, {}, allow_tank=False, handoffs=[PASS])
            check_buckets(flow, rows, pours)
        match(THROW, deposit)
        with self.assertRaisesRegex(ValueError, "order"):
            match(deposit, THROW)

    def test_two_carriers_same_receiver_must_reestablish_a_return_plan(self):
        other = "4" * 32
        moves = [PASS, Handoff(21, other, UPPER)]
        stock = [FILL, FILL.replace(LOWER, other), GIVE, TAKE, THROW, GIVE.replace(LOWER, other), TAKE, THROW]
        flow = audit_water(stock, {}, {}, allow_tank=False, handoffs=moves)
        before = [CARRIER, WAIT, duty(12, other, "ApproachingFire", full=True), HOME, RECEIVE, APPLY]
        ready = duty(19, UPPER, "AtPoint")
        after = [duty(21, other, "Returning", bound=False), duty(21, UPPER, "ApproachingFire", full=True),
                 duty(23, UPPER, "Returning", bound=False, applied="34,24,4")]
        rows = [*before, ready, *after]
        pours = water_trips(rows, [], ignition=0, handoffs=moves)
        self.assertEqual(pours, [(18, "34,23,4"), (23, "34,24,4")])
        check_buckets(flow, rows, pours)
        with self.assertRaisesRegex(ValueError, "not waiting"):
            water_trips([*before, *after], [], ignition=0, handoffs=moves)
        still_bound = duty(18, UPPER, "Returning", applied="34,23,4")
        with self.assertRaisesRegex(ValueError, "Still bound"):
            water_trips([*before[:-1], still_bound, ready, *after], [], ignition=0, handoffs=moves)

    def test_loaded_relay_resumes_with_both_saved_buckets_and_only_one_lift_left(self):
        other = "4" * 32
        second = Handoff(21, other, UPPER)
        next_bucket = duty(12, other, "ApproachingFire", full=True)
        finish = [APPLY, duty(19, UPPER, "AtPoint"), duty(21, other, "Returning", bound=False),
                  duty(21, UPPER, "ApproachingFire", full=True),
                  duty(23, UPPER, "Returning", bound=False, applied="34,24,4")]
        original_rows = [CARRIER, WAIT, next_bucket, HOME, RECEIVE, *finish]
        replay_rows = [duty(16, other, "ApproachingFire", full=True), HOME, RECEIVE, *finish]
        spent = [THROW, GIVE.replace(LOWER, other), TAKE, THROW]
        original = audit_water([FILL, FILL.replace(LOWER, other), GIVE, TAKE, *spent], {}, {},
                               allow_tank=False, handoffs=[PASS, second])
        opening = [f"bucket {actor} Open 1 1 -" for actor in (UPPER, other)]
        replay = audit_water([*opening, *spent], {}, {}, allow_tank=False,
                             loaded_workers=[UPPER, other], handoffs=[second])
        for flow, rows in [(original, original_rows), (replay, replay_rows)]:
            pours = water_trips(rows, [], ignition=0, handoffs=flow.handoffs)
            check_buckets(flow, rows, pours)
        verify_loaded_relay(16, original, replay, original_rows, replay_rows)
        with self.assertRaisesRegex(ValueError, "loaded delivery"):
            verify_loaded_relay(16, original, replay, original_rows, replay_rows[1:])
        shifted = [*replay_rows[:-1], duty(24, UPPER, "Returning", bound=False, applied="34,24,4")]
        with self.assertRaisesRegex(ValueError, "timing"):
            verify_loaded_relay(16, original, replay, original_rows, shifted)
        with self.assertRaisesRegex(ValueError, "outstanding pass"):
            verify_loaded_relay(16, original, replace(replay, handoffs=[PASS, second]), original_rows, replay_rows)
        with self.assertRaisesRegex(ValueError, "new water"):
            verify_loaded_relay(16, original, replace(replay, pickups=[(other, "-")]), original_rows, replay_rows)

        with self.assertRaisesRegex(ValueError, "empty walk"):
            verify_loaded_relay(16, original, replay, original_rows, [r for r in replay_rows if r != HOME])
        extra = duty(17, "5" * 32, "FetchingWater")
        with self.assertRaisesRegex(ValueError, "Unexpected volunteer"):
            verify_loaded_relay(16, original, replay, original_rows, [*replay_rows[:3], extra, *finish])
