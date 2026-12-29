import unittest

from bell_cost import DutyCost, duty_cost
from bell_crew import active_duties, check_reloaded_crew, check_runner_limit
from hill import check_hill_crew
from incident import PINE
from recall import history


def event(step, actor, phase, *, full=False, owned=None):
    if owned is None:
        owned = phase != "Idle"
    bound = full or phase in ("FetchingWater", "AwaitingCredit")
    return (str(PINE.hit + step), actor * 32, phase, str(full), str(owned), str(bound), "-", "-", "Inactive")


def log(rows):
    return "\n".join("DUTY tick=%s actor=%s phase=%s loaded=%s owned=%s bound=%s applied=%s abort=%s escape=%s"
                     % row for row in rows)


class BellCrewTests(unittest.TestCase):
    def test_opening_requires_each_saved_worker_once_in_the_same_role(self):
        saved = {"a" * 32: ({"Phase": 4}, {"Assigned": True}),
                 "b" * 32: ({"Phase": 3, "ReturnOnly": True}, {"Assigned": True}),
                 "c" * 32: ({"Phase": 3, "ReturnOnly": False}, {"Assigned": False})}
        fetch = event(0, "a", "FetchingWater")
        deposit = event(0, "b", "Returning", full=True)
        empty = event(0, "c", "Returning")
        end = [event(2, actor, "Idle") for actor in "abc"]
        check_reloaded_crew([deposit, empty, fetch, *end], PINE.hit, saved)
        for change in ([], [fetch, fetch], [event(1, "a", "FetchingWater")], [event(0, "d", "FetchingWater")],
                       [event(0, "a", "AwaitingCredit")], [event(0, "a", "FetchingWater", owned=False)]):
            with self.subTest(change=change), self.assertRaises(ValueError):
                check_reloaded_crew([deposit, empty, *change, *end], PINE.hit, saved)
        with self.assertRaises(ValueError):
            check_reloaded_crew([event(0, "c", "Returning", full=True), event(0, "b", "Returning"),
                                 fetch, *end], PINE.hit, saved)

    def test_tank_backup_waits_for_empty_walks_but_not_independent_deposits(self):
        start = event(1, "a", "ApproachingFire", full=True)
        deposit = event(2, "a", "Returning", full=True)
        replacement = event(2, "b", "FetchingWater")
        for change in ([replacement, deposit], [deposit, replacement]):
            active = active_duties([start, *change], tanks_only=True)
            self.assertEqual(set(active), {"a" * 32, "b" * 32})
        for busy in (event(1, "a", "FetchingWater"), event(1, "a", "Returning")):
            rows = [busy, replacement, event(3, "a", "Idle")]
            with self.assertRaisesRegex(ValueError, "one emergency tank runner at step 2"):
                active_duties(rows, tanks_only=True)
            active_duties(rows)
            with self.assertRaisesRegex(ValueError, "at dawn"):
                check_runner_limit(rows)

    def test_hillside_checkpoint_preserves_the_worker_and_pending_pickup(self):
        actor = "a" * 32
        manager = {"RunningExecutorId": "BorrowedDutyExecutor", "RunningBehavior": actor + ":BorrowedDutyBehavior",
                   "ReturnToBehavior": False}
        job = {"Phase": 4, "ReturnOnly": False, "WaterSortie": True, "BackupTank": "tank"}
        components = {"BehaviorManager": manager, "Wildfire.BorrowedDutyExecutor": job,
                      "Wildfire.BorrowedReturn": {"Assigned": True}}
        after = [{"Id": actor, "Components": components}]
        fetch = event(1, "a", "FetchingWater")
        check_hill_crew([fetch], after, tanks_only=True)
        for row in (event(1, "b", "FetchingWater"), event(1, "a", "AwaitingCredit"),
                    event(1, "a", "FetchingWater", owned=False), (*fetch[:5], "False", *fetch[6:])):
            with self.subTest(row=row), self.assertRaises(ValueError):
                check_hill_crew([row], after, tanks_only=True)
        job["Intake"] = "bank"
        with self.assertRaisesRegex(ValueError, "pickup source"):
            check_hill_crew([fetch], after, tanks_only=True)
        del job["BackupTank"]
        check_hill_crew([fetch], after, tanks_only=False)
        with self.assertRaisesRegex(ValueError, "pickup source"):
            check_hill_crew([fetch], after, tanks_only=True)

    def test_later_transitions_keep_the_expected_cargo_and_return_assignment(self):
        fetch = event(0, "a", "FetchingWater")
        end = event(4, "a", "Idle")
        for phase in ("FetchingWater", "AwaitingCredit", "ApproachingFire", "AwaitingApplication"):
            full = phase in ("ApproachingFire", "AwaitingApplication")
            valid = event(1, "a", phase, full=full)
            check_runner_limit([fetch, valid, end])
            wrong_load = (*valid[:3], str(not full), *valid[4:])
            unbound = (*valid[:5], "False", *valid[6:])
            for bad in (wrong_load, unbound):
                with self.subTest(bad=bad), self.assertRaises(ValueError):
                    check_runner_limit([fetch, bad, end])

        with self.assertRaisesRegex(ValueError, "Unknown volunteer duty"):
            check_runner_limit([fetch, event(1, "a", "Unknown"), end])

    def test_waiting_for_storage_preserves_water_without_taking_a_crew_slot(self):
        waiting = event(1, "a", "Idle", full=True)
        retry = event(2, "a", "Returning", full=True)
        replacements = [event(1, actor, "FetchingWater") for actor in "bcd"]
        end = [event(3, actor, "Idle") for actor in "abcd"]
        check_runner_limit([event(0, "a", "Returning", full=True), waiting, *replacements, retry, *end])

    def test_bucket_pass_changes_hands_without_an_extra_outbound_worker(self):
        rows = [event(0, "a", "ApproachingFire", full=True), event(0, "b", "ApproachingFire", full=True)]
        # The receiver appears first in the observer and reaches the throwing
        # spot on a later update of this same fire step.
        rows += [event(1, "c", "ApproachingFire", full=True), event(1, "a", "Returning"),
                 event(1, "c", "AwaitingApplication", full=True)]
        self.assertEqual(duty_cost(rows, PINE.hit + 2), DutyCost(3, 5, 3, 2))

    def test_shift_change_is_independent_of_worker_enumeration_order(self):
        start = [event(0, actor, "FetchingWater") for actor in "abc"]
        home = event(1, "a", "Returning")
        release = event(2, "a", "Idle")
        replacement = event(2, "d", "FetchingWater")
        end = [event(5, actor, "Idle") for actor in "bcd"]
        for change in ([replacement, release], [release, replacement]):
            rows = start + [home, *change, *end]
            self.assertEqual(history(log(rows)), [(0, actor * 32) for actor in "abc"] + [(2, "d" * 32)])
        with self.assertRaises(ValueError):
            history(log(start + [home, replacement, event(3, "a", "Idle"), *end]))

    def test_returning_bucket_uses_labor_without_occupying_a_place(self):
        rows = [event(0, actor, "FetchingWater") for actor in "abc"]
        rows += [event(1, "b", "ApproachingFire", full=True), event(2, "b", "Returning", full=True),
                 event(3, "d", "FetchingWater")]
        rows += [event(5, actor, "Idle") for actor in "abcd"]
        self.assertEqual(history(log(rows))[-1], (3, "d" * 32))
        self.assertEqual(duty_cost(rows, PINE.hit + 5), DutyCost(4, 17, 4, 3))

    def test_a_saved_return_needs_executor_ownership_even_without_a_crew_slot(self):
        with self.assertRaises(ValueError):
            check_runner_limit([event(0, "a", "Returning", full=True, owned=False), event(1, "a", "Idle")])

    def test_a_deposit_and_a_departure_do_not_inflate_peak_deliveries(self):
        start = event(0, "a", "ApproachingFire", full=True)
        returning = event(1, "a", "Returning", full=True)
        replacement = event(1, "b", "FetchingWater")
        for change in ([returning, replacement], [replacement, returning]):
            rows = [start, *change, event(2, "a", "Idle"), event(3, "b", "Idle")]
            self.assertEqual(duty_cost(rows, PINE.hit + 3), DutyCost(2, 4, 2, 1))

    def test_recall_does_not_skip_an_unowned_delivery_or_an_unreadable_transition(self):
        start, end = event(0, "a", "FetchingWater"), event(5, "a", "Idle")
        bad = event(1, "a", "ApproachingFire", full=True, owned=False)
        for row in (log([bad]), "DUTY tick=16321 actor=truncated", log([start]), log([end, start])):
            with self.subTest(row=row), self.assertRaises(ValueError):
                history("\n".join([log([start]), row, log([end])]))
