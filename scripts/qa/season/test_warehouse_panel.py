import re
from unittest import TestCase

from warehouse_panel import check_panel, check_reserve, check_survey

WATCH = """BELL_LINK tick=0 district=True instant=True operational=True hot=False damage=False door=one
WAREHOUSE_PANEL tick=0 text=Keepers assigned: 0/1. / No keeper assigned.
WAREHOUSE_PANEL tick=1 text=Keepers assigned: 1/1. / Waiting for the keeper to arrive at the bell.
WAREHOUSE_PANEL tick=5 text=Keepers assigned: 1/1. / Enable fire brigade duty / 0 opted in · 0 staffed
BELL_LINK tick=84 district=True instant=True operational=False hot=True damage=False door=one
DISTRICT tick=84 staff=0 keeper=False status=No keeper assigned.
WAREHOUSE_PANEL tick=84 text=Unsafe heat has closed this bell. It cannot call volunteers. / Range
BELL_LINK tick=211 district=True instant=True operational=True hot=False damage=False door=one
WAREHOUSE_PANEL tick=211 text=Keepers assigned: 1/1. / Keeper off duty.
"""


class WarehousePanelTests(TestCase):
    def test_heat_dismissal_and_reopening(self):
        check_panel(WATCH, False)

    def test_compact_status_keeps_shift_and_closure_distinct(self):
        log = re.sub(r"Keepers assigned: [01]/1. / ([^\n]+)", r"\1 / Staffed workplaces 0/0 · Returned water 0/3", WATCH)
        check_panel(log.replace(" It cannot call volunteers. / Range", ""), False)

    def test_reject_disconnection_and_unexplained_stop(self):
        for old, new in (("district=True", "district=False"), ("hot=True", "hot=False"), ("door=one", "door=two")):
            with self.subTest(error=new), self.assertRaises(ValueError):
                check_panel(WATCH.replace(old, new, 1), False)

    def test_unstaffed_text_cannot_replace_heat_warning(self):
        with self.assertRaisesRegex(ValueError, "closure"):
            check_panel(WATCH.replace("Unsafe heat", "No keeper assigned."), False)

    def test_corrected_text_cannot_hide_a_false_vacancy_during_closure(self):
        panel = "WAREHOUSE_PANEL tick=84 text="
        log = WATCH.replace(panel, panel + "Keepers assigned: 0/1. / No keeper assigned.\n" + panel)
        with self.assertRaisesRegex(ValueError, "closure"):
            check_panel(log, False)

    def test_stale_closure_after_reopening(self):
        with self.assertRaisesRegex(ValueError, "open bell"):
            check_panel(WATCH.split("WAREHOUSE_PANEL tick=211")[0], False)

    def test_active_shore_delivery_must_be_visible(self):
        watch = WATCH.split("BELL_LINK tick=84")[0]
        staff = " / Staffed workplaces 9/58 · Water at bell 0/3\n"
        watch += "WAREHOUSE_PANEL tick=8 text=Collecting water at the shore." + staff
        watch += "WAREHOUSE_PANEL tick=9 text=1 delivering · 2 returning with water" + staff
        check_panel(watch, True, prepared=True)
        with self.assertRaisesRegex(ValueError, "Missing shore delivery"):
            check_panel(watch.replace("1 delivering", "1 fetching"), True, prepared=True)

    def test_bell_return_needs_a_deposit_and_saved_water(self):
        log = "".join(f"WAREHOUSE_PANEL tick={t} text=Returned water at the bell · {t}/3 / Range\n" for t in (0, 1))
        bell = {"Template": "Wildfire.FireBell.Folktails", "Components": {}}
        with self.assertRaisesRegex(ValueError, "reserve"):
            check_reserve(log, [bell], 1)
        bell["Components"]["Inventory:Wildfire.BucketReturns"] = {"Storage": {"Goods": [{"Good": "Water", "Amount": 1}]}}
        with self.assertRaisesRegex(ValueError, "reserve"):
            check_reserve(log, [bell], 0)
        check_reserve(log, [bell], 1)
        check_reserve(log.replace("Returned water at the bell ·", "Water at bell"), [bell], 1)
        incoming = log.replace("Returned water at the bell ·", "Water at bell").replace("1/3", "1/3 (+2)")
        check_reserve(incoming, [bell], 1)
        with self.assertRaisesRegex(ValueError, "reserve"):
            check_reserve(incoming, [bell], 0)

    def test_water_camera_target_must_be_a_dry_bank_with_a_marker(self):
        log = ("BANK_SURVEY tick=3 moved=True target=96.50,5.00,68.50 icon=True "
               "text=Volunteers still need a safe route\nBANK_CLEARED tick=18\n")
        check_survey(log, "paper-room")
        for old, new in (("icon=True", "icon=False"), ("96.50", "95.50"), ("BANK_CLEARED", "STALE")):
            with self.subTest(change=new), self.assertRaises(ValueError):
                check_survey(log.replace(old, new), "paper-room")

    def test_dry_basin_gives_guidance_in_place(self):
        log = ("BANK_SURVEY tick=3 moved=False target=92.00,5.00,73.00 icon=False "
               "text=No pickup within 16 tiles. Keep more than 0.2 m.\nBANK_CLEARED tick=19\n")
        check_survey(log, "paper-dry")
        with self.assertRaisesRegex(ValueError, "Empty basin"):
            check_survey(log.replace("moved=False", "moved=True"), "paper-dry")
