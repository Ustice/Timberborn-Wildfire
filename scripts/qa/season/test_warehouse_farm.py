from types import SimpleNamespace
from unittest import TestCase

from warehouse_farm import CELL, OUTPUT, SATCHEL, check_flags, check_growth, ledger


def inventory(amount):
    return {"Storage": {"Goods": [{"Good": "FertileAsh", "Amount": amount}]}}


def flag(x, amount):
    return {"Template": "GathererFlag.Folktails", "Components": {
        "BlockObject": {"Coordinates": {"X": x, "Y": 68, "Z": 5}},
        OUTPUT: inventory(amount),
    }}


class FarmStockTests(TestCase):
    def test_one_native_tick_cannot_mask_a_lost_or_duplicate_dose(self):
        check_growth(.75, .75, .25, 0)
        check_growth(.75, .75 + .25/768, .25, 1)
        for change, rewind in ((.0001, 0), (-.0001, 1), (.0004, 1), (.0007, 2)):
            with self.subTest(change=change, rewind=rewind), self.assertRaises(ValueError):
                check_growth(.75, .75 + change, .25, rewind)

    def test_distinguish_transit_from_loss_and_duplication(self):
        entities = {"a": flag(68, 20), "b": flag(69, 20)}
        opening = ledger(SimpleNamespace(air=[2 << 9, 1 << 9]), entities)
        self.assertEqual(opening.total, 43)
        entities["a"] = flag(68, 19)
        entities["farm"] = {"Template": "EfficientFarmHouse.Folktails", "Components": {}}
        entities["farmer"] = {"Template": "BeaverAdult", "Components": {
            SATCHEL: inventory(1), "Worker": {"Workplace": "farm"},
            "Wildfire.FertilizerJob": {"OrderCell": CELL, "Source": "a:Wildfire.FertileAshOutput"},
        }}
        entities["gatherer"] = {"Template": "BeaverAdult", "Components": {
            "GoodCarrier": {"CarriedGood": {"GoodAmount": {"Good": "FertileAsh", "Amount": 1}}}
        }}
        ledger(SimpleNamespace(air=[2 << 9]), entities).check_balance(opening, "return")
        for amount in (1, 3):
            with self.assertRaisesRegex(ValueError, "Lost or duplicated"):
                ledger(SimpleNamespace(air=[amount << 9]), entities).check_balance(opening, "return")

    def test_check_both_flags_while_off_duty_and_after_refill(self):
        log = """FARM_FLAG x=68 stock=19 work=True warning=False
FARM_FLAG x=69 stock=20 work=True warning=False
FARM_FLAG x=68 stock=20 work=True warning=False
FARM_FLAG x=68 stock=20 work=False warning=False
FARM_FLAG x=69 stock=20 work=False warning=False"""
        full, paid = (20, 20), (19, 20)
        check_flags(log, paid, paid)
        start = "FARM_FLAG x=68 stock=20 work=True warning=False\n"
        check_flags(start + log, full, paid)
        with self.assertRaisesRegex(ValueError, "gathering status"):
            check_flags(log.replace("work=False warning=False", "work=False warning=True"), paid, paid)
        with self.assertRaisesRegex(ValueError, "shift change"):
            check_flags(log.rsplit("\n", 1)[0], paid, paid)
        with self.assertRaisesRegex(ValueError, "withdrawal"):
            check_flags(log, full, full)
