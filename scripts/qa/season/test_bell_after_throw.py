import unittest

from bell_after_throw import START, check_back_at_work, check_calls, check_opening
from bell_crew import check_runner_limit
from district import water_trips


def duty(age, actor, phase, loaded=False):
    owned = phase != "Idle"
    bound = loaded or phase in ("FetchingWater", "AwaitingCredit")
    return (str(START + age), actor, phase, str(loaded), str(owned), str(bound), "-", "-", "Inactive")


def replacement(actor):
    trip = dict(Phase=4, Bell="bell", WaterSortie=True, Cancel=False, ReturnOnly=False, Donor="mill")
    return {"Id": actor, "Components": {
        "Wildfire.BorrowedDutyExecutor": trip, "Wildfire.BorrowedReturn": {"Assigned": True},
        "Worker": {"Workplace": "mill"},
        "BehaviorManager": {"RunningBehavior": actor + ":BorrowedDutyBehavior",
                            "RunningExecutorId": "BorrowedDutyExecutor", "ReturnToBehavior": False}}}


class AfterThrowTests(unittest.TestCase):
    def test_first_call_still_precedes_release_and_only_later_calls_prove_recruitment(self):
        crew = dict(empty="a", delivery="b", deposit="c")
        early = duty(2, "d", "FetchingWater")
        throw = (*duty(3, "b", "Returning")[:6], "1,2,3", "-", "Inactive")
        home = duty(5, "a", "Idle")
        self.assertEqual(check_calls([early, throw, home, duty(7, "a", "FetchingWater")], crew), {"a"})
        self.assertEqual(check_calls([early, throw, home, duty(5, "e", "FetchingWater")], crew), set())
        for bad in ([throw, home], [early, early, throw, home], [early, home]):
            with self.assertRaises(ValueError):
                check_calls(bad, crew)

    def test_rotation_requires_native_production_and_three_other_active_runners_at_that_bell(self):
        employee = {"Id": "a-b", "Components": {
            "Worker": {"Workplace": "shop"}, "Enterer": {"CurrentBuilding": "shop"},
            "BehaviorManager": {"RunningBehavior": "shop:ProduceWorkplaceBehavior",
                                "RunningExecutorId": "ProduceExecutor"}}}
        runners = [replacement(actor) for actor in "cde"]

        def verify(entities):
            check_back_at_work([employee, *entities], "ab", "shop", "bell")

        verify(runners)
        for invalid in (runners[:2], [*runners, replacement("f")], [runners[0], *runners[:2]]):
            with self.assertRaisesRegex(ValueError, "replacement crew"):
                verify(invalid)
        for field, value in (("Bell", "other"), ("Phase", 3), ("Cancel", True), ("Donor", "other")):
            runner = replacement("f")
            runner["Components"]["Wildfire.BorrowedDutyExecutor"][field] = value
            with self.subTest(field=field), self.assertRaises(ValueError):
                verify([*runners[:2], runner])
        for component, key in (("Worker", "Workplace"), ("Enterer", "CurrentBuilding"),
                               ("BehaviorManager", "RunningBehavior"), ("BehaviorManager", "RunningExecutorId")):
            state = employee["Components"][component]
            original = state[key]
            state[key] = "other"
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, "resume production"):
                verify(runners)
            state[key] = original

    def test_fresh_call_must_wait_for_room_but_a_deposit_can_resume(self):
        start = [duty(0, "a", "Returning"), duty(0, "b", "ApproachingFire", True),
                 duty(0, "c", "Returning", True), duty(1, "d", "FetchingWater")]
        home = duty(5, "a", "Idle")
        ends = [duty(9, actor, "Idle") for actor in "bcde"]
        for departure_first in (True, False):
            with self.subTest(departure_first=departure_first):
                change = [home, duty(5, "e", "FetchingWater")]
                if departure_first:
                    change.reverse()
                check_runner_limit(start + change + ends)
        # The fourth runner was the actual regression at age 42. The
        # full bucket on an independent return is never a fourth runner.
        early_call = start + [duty(2, "e", "FetchingWater"), home] + ends
        with self.assertRaisesRegex(ValueError, "three Fire Bell runners at step 42"):
            check_runner_limit(early_call)
        check_runner_limit(early_call, unassigned={"a"})

    def test_legacy_walker_only_exempt_on_the_way_home(self):
        rows = [duty(0, "a", "Returning"), duty(1, "a", "Idle")]
        rows += [duty(2, actor, "FetchingWater") for actor in "bcda"]
        with self.assertRaisesRegex(ValueError, "three Fire Bell runners"):
            check_runner_limit(rows, unassigned={"a"})

    def test_only_a_saved_water_unit_can_begin_with_a_deposit(self):
        rows = [duty(0, "a", "Returning", True), duty(1, "a", "Idle", True),
                duty(8, "a", "Returning", True), duty(10, "a", "Idle")]
        self.assertEqual(water_trips(rows, [], opening={"a"}), [])
        with self.assertRaisesRegex(ValueError, "Unobserved pickup"):
            water_trips(rows, [])
        with self.assertRaisesRegex(ValueError, "Missing saved shore bucket"):
            water_trips(rows[1:], [], opening={"a"})
        with self.assertRaisesRegex(ValueError, "Unobserved saved shore bucket"):
            water_trips(rows, [], opening={"a", "b"})

    def test_crew_count_and_warning_must_be_ready_on_the_opening_field(self):
        panel = "BELL_PANEL age=40 update=116 text=Fetching 0 · Delivering 1 · Returning 1"
        focus = "wildfire_timberborn_player_fire_alert_focus_ready cell_index=1"
        alert = f"wildfire_restored_fire_alert tick={START} cell=1"
        next_step = f"INCIDENT tick={START+1} flames=2"
        log = "\n".join([panel, focus, alert, next_step])
        check_opening(log, [0, 8192])
        compact = log.replace("Fetching 0 · Delivering 1 · Returning 1", "1 delivering · 1 returning")
        check_opening(compact, [0, 8192])
        with self.assertRaises(ValueError):
            check_opening(compact.replace("1 returning", "1 returning with water"), [0, 8192])
        for wrong in (log.replace("Returning 1", "Returning 0"), log.replace("cell_index=1", "cell_index=0"),
                      log.replace("cell=1", "cell=0"), "\n".join([panel, next_step, focus, alert])):
            with self.subTest(wrong=wrong), self.assertRaises(ValueError):
                check_opening(wrong, [0, 8192])
