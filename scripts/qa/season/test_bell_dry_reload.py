import unittest

from bell_dry_reload import check_panel, check_work
from bell_resume import START, restored_warning
from bell_water import audit_water, check_buckets

ACTOR = "a" * 32
SHOP = "b" * 32
OTHER = "c" * 32
OPEN = f"bucket {ACTOR} Open 1 1 -"
EMPTY = f"bucket {ACTOR} None 0 0 -"
PICKUP = f"bucket {ACTOR} Produced 1 1 -"
DELIVERY = ("10", ACTOR, "ApproachingFire", "True", "True", "True", "-")
RETREAT = ("20", ACTOR, "Returning", "True", "True", "True", "-")
RELEASE = ("26", ACTOR, "Idle", "False", "False", "False", "-")
ROWS = [DELIVERY, RETREAT, RELEASE]


class DryReloadTests(unittest.TestCase):
    def test_the_loaded_warning_must_match_the_actual_mid_trip_checkpoint(self):
        focus = "wildfire_timberborn_player_fire_alert_focus_ready cell_index=1"
        alert = f"wildfire_restored_fire_alert tick={START} cell=1"
        step = f"INCIDENT tick={START+1} flames=1"
        opening = f"{focus}\n{alert}\n"
        self.assertEqual(restored_warning(opening + step, START, [0, 8192]), opening)
        for wrong in (opening + opening + step, opening + step + "\n" + alert, alert + "\n" + step,
                      opening.replace(str(START), str(START-10)) + step):
            with self.subTest(wrong=wrong), self.assertRaises(ValueError):
                restored_warning(wrong, START, [0, 8192])

    def test_selected_bell_tracks_saved_deliveries_then_explains_and_clears_the_retreat(self):
        opening = "BELL_PANEL age=10 update=66 text=Fetching 1 · Delivering 2 · Returning 0"
        turn = "BELL_PANEL age=20 update=82 text=All 3 volunteers are returning (3 with water)."
        smoke = " / Smoke blocked a throwing spot."
        fresh = "BELL_PANEL age=27 update=94 text=A volunteer is collecting water at the shore."
        check_panel("\n".join([opening, turn + smoke, fresh]))
        compact = opening.split("text=")[0] + "text=1 fetching · 2 delivering / Staffed workplaces 9/13 · Water at bell 0/3"
        recall = turn.replace("(3 with water)", "with water")
        check_panel("\n".join([compact, recall + smoke, fresh]))
        with self.assertRaises(ValueError):
            check_panel("\n".join([compact.replace("2 delivering", "1 delivering"), recall + smoke, fresh]))
        for messages in ([turn + smoke, fresh], [opening, turn, fresh], [opening, turn + smoke, fresh + smoke]):
            with self.subTest(messages=messages), self.assertRaises(ValueError):
                check_panel("\n".join(messages))

    def test_replacement_can_fetch_before_the_last_smoky_bucket_returns(self):
        smoke = " / Smoke blocked a throwing spot."

        def panel(*lines):
            check_panel("\n".join(f"BELL_PANEL age={i} update={i} text={line}" for i, line in enumerate(lines)))

        retreat = ["1 fetching · 2 delivering", "All 3 volunteers are returning with water." + smoke,
                   "1 fetching · 3 returning with water" + smoke]
        for crew in ("2 fetching", "3 fetching"):
            panel(*retreat, crew + " / Staffed workplaces 9/13 · Water at bell 0/3")
            with self.assertRaisesRegex(ValueError, "stale smoke"):
                panel(*retreat, crew + smoke, "Collecting water at the shore.")
        for missing in ("4 fetching", "1 fetching · 2 returning with water", "3 delivering"):
            with self.assertRaises(ValueError):
                panel(*retreat, missing)

    def test_no_new_water_on_reload(self):
        flow = audit_water([OPEN, EMPTY], {}, {}, allow_tank=False, loaded_workers={ACTOR})
        self.assertEqual(flow.opening, {ACTOR})
        self.assertFalse(flow.pickups or flow.throws or flow.carried)
        self.assertEqual(flow.deposits, {ACTOR: 1})
        check_buckets(flow, ROWS, [])
        check_work(ROWS, {ACTOR: SHOP}, [("53", ACTOR, SHOP)])

    def test_only_expected_unreserved_opening_buckets_count(self):
        for lines in ([], [PICKUP], [OPEN, OPEN], [OPEN.replace(ACTOR, OTHER)], [OPEN.replace("1 1", "1 0")]):
            with self.subTest(lines=lines), self.assertRaises(ValueError):
                audit_water(lines, {}, {}, allow_tank=False, loaded_workers={ACTOR})
        with self.assertRaises(ValueError):
            audit_water([OPEN], {}, {}, allow_tank=False)

    def test_original_carrier_must_be_clear_of_duty_and_at_the_same_job(self):
        for records in ([], [("20", ACTOR, SHOP)], [("53", OTHER, SHOP)], [("53", ACTOR, OTHER)]):
            with self.subTest(records=records), self.assertRaises(ValueError):
                check_work(ROWS, {ACTOR: SHOP}, records)
        with self.assertRaises(ValueError):
            check_work([DELIVERY, RELEASE], {ACTOR: SHOP}, [("53", ACTOR, SHOP)])
