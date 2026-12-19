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

    def test_salvage_accounts_for_stock_only_and_requires_a_distinct_pile(self):
        def inventory(good, amount):
            return {"Storage": {"Goods": [{"Good": good, "Amount": amount}]}}
        owner = self.before[1]["old"]["Components"]
        owner["Inventory:ConstructionSite"] = inventory("Log", 5)
        owner["Inventory:Stockpile"] = inventory("Water", 1200)
        with self.assertRaisesRegex(ValueError, "independent"):
            check_order(self.before, self.after, self.receipt, salvage=True)
        pile = {"Inventory:GoodStack": inventory("Water", 1200)}
        pile_key = base64.b64encode(b"recovered_stock:entity:pile").decode()
        self.after[0]["Snapshot"] += f"BURN\t{pile_key}\t0\t0\n"
        self.after[1]["pile"] = {"Template": "RecoveredGoodStack", "Components": pile}
        check_order(self.before, self.after, self.receipt, salvage=True)
        for good, amount in (("Log", 5), ("Water", 1199), ("Water", 1201)):
            pile["Inventory:GoodStack"] = inventory(good, amount)
            with self.assertRaisesRegex(ValueError, "duplicated"):
                check_order(self.before, self.after, self.receipt, salvage=True)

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

    def storage(self, template="SmallTank.IronTeeth"):
        self.before[1]["old"]["Template"] = self.after[1]["new"]["Template"] = template
        self.before[0]["Snapshot"] = self.before[0]["Snapshot"].replace(
            base64.b64encode(b"structure:entity:old").decode(), base64.b64encode(b"stockpile:entity:old").decode())
        prior = self.before[1]["old"]["Components"]
        prior["Inventory:ConstructionSite"] = {"Storage": {"Goods": [{"Good": "Log", "Amount": 15}]}}
        return prior

    def test_empty_storage_retires_the_stockpile_and_keeps_its_settings(self):
        prior = self.storage()
        prior["SingleGoodAllower"] = {"AllowedGood": "Badwater"}
        prior["HaulPrioritizable"] = {"Prioritized": True}
        prior["GoodSupplier"] = {"IsSupplying": True}
        for key in ("SingleGoodAllower", "HaulPrioritizable", "GoodSupplier"):
            self.order[key] = prior[key]
        check_order(self.before, self.after, self.receipt)
        for key in ("SingleGoodAllower", "HaulPrioritizable", "GoodSupplier", "Emptiable", "GoodObtainer"):
            with self.subTest(key=key):
                after = copy.deepcopy(self.after)
                site = after[1]["new"]["Components"]
                if key in site:
                    del site[key]
                else:
                    site[key] = {"IsMarkedForEmptying" if key == "Emptiable" else "IsObtaining": True}
                with self.assertRaisesRegex(ValueError, "preferences"):
                    check_order(self.before, after, self.receipt)

    def test_storage_cannot_drop_goods_or_substitute_structure_damage(self):
        wrong = copy.deepcopy(self.before[0])
        prior = self.storage("LargePile.Folktails")
        check_order(self.before, self.after, self.receipt)
        with self.assertRaisesRegex(ValueError, "damage"):
            check_order((wrong, self.before[1]), self.after, self.receipt)
        prior["Inventory:Stockpile"] = {"Storage": {"Goods": [{"Good": "Log", "Amount": 1}]}}
        with self.assertRaisesRegex(ValueError, "Original still had stock"):
            check_order(self.before, self.after, self.receipt)

    def test_pause_covers_smoke_and_clock_phase(self):
        prior = SimpleNamespace(tick=7, phase=1, time=10, seed=11, cells=(0,), air=(1,))
        for key in ("phase", "air"):
            changed = copy.copy(prior)
            setattr(changed, key, 0)
            with self.assertRaisesRegex(ValueError, "field"):
                check_paused(prior, changed)
