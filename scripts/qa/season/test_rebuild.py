import base64
import copy
from types import SimpleNamespace
import unittest

from rebuild import check_order, check_paused


class RebuildTest(unittest.TestCase):
    def setUp(self):
        self.receipt = "wildfire_owned_player_rebuild original=old replacement=new full_cost=True"
        header = "WF\t2\nOWNED\t...\nASH\t1\n"
        owner = base64.b64encode(b"structure:entity:old").decode()
        common = {"Template": "Lodge.Folktails", "Components": {
            "BlockObject": {"Orientation": "Cw90", "Coordinates": {"X": 1, "Y": 3, "Z": 2}},
            "PausableBuilding": {"Paused": True}}}
        self.before = ({"Snapshot": header + f"BURN\t{owner}\t2\t11\n"}, {"old": common, "neighbor": {}})
        self.after = ({"Snapshot": header}, {"new": copy.deepcopy(common), "neighbor": {}})
        self.order = self.after[1]["new"]["Components"]
        self.order.update({"BlockObjectState": {"Finished": False},
                           "ConstructionSite": {"BuildTimeProgressInHours": 0}})

    def test_replacement_retires_only_the_original_damage(self):
        self.assertEqual(check_order(self.before, self.after, self.receipt)["Template"], "Lodge.Folktails")
        self.after[0]["Snapshot"] = self.before[0]["Snapshot"]
        with self.assertRaisesRegex(ValueError, "retire"):
            check_order(self.before, self.after, self.receipt)

    def test_wrong_owner_or_refund_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "receipt"):
            check_order(self.before, self.after, self.receipt.replace("old", "other"))
        self.after[1]["neighbor"]["Stock"] = 1
        with self.assertRaisesRegex(ValueError, "refund"):
            check_order(self.before, self.after, self.receipt)

    def test_no_free_materials_or_work_and_no_lost_preferences(self):
        for key, data, reason in (
            ("Inventory:ConstructionSite", {"Storage": {"Goods": [{"Good": "Log", "Amount": 1}]}}, "stock"),
            ("ConstructionSite", {"BuildTimeProgressInHours": 1}, "progress"),
            ("PausableBuilding", {}, "Pause"),
            ("BlockObject", {"Orientation": "Cw180"}, "Placement"),
        ):
            with self.subTest(key=key):
                after = copy.deepcopy(self.after)
                after[1]["new"]["Components"][key] = data
                with self.assertRaisesRegex(ValueError, reason):
                    check_order(self.before, after, self.receipt)

    def test_pause_covers_smoke_and_clock_phase(self):
        prior = SimpleNamespace(tick=7, phase=1, time=10, seed=11, cells=(0,), air=(1,))
        for key in ("phase", "air"):
            changed = copy.copy(prior)
            setattr(changed, key, 0)
            with self.assertRaisesRegex(ValueError, "field"):
                check_paused(prior, changed)
