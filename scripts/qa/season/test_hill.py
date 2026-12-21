from unittest import TestCase

from hill import pollute, recall_opening, return_credits, verify_refill_route, verify_sprays


def spray(remaining):
    return [dict(water=str(remaining), cloud=str(age << 12), present="True") for age in (2, 1, 0)]


def transfers(*levels):
    return "\n".join(f"HILL transfer=None water={n}" for n in levels)


class HillsideTest(TestCase):
    def test_only_the_assigned_operator_must_wait_walk_clear_and_deliver(self):
        samples = [dict(tick=str(i), actor="1", present=str(i != 2), water="0", cloud="0", waiting=str(i == 1))
                   for i in (1, 2, 3)]
        samples[-1]["cloud"] = str(2 << 12)  # Spent the delivery immediately.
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

    def test_unrelated_tank_refill_after_a_bell_return_is_not_a_second_deposit(self):
        rows = ["tank t Open 29 29 -", "tank bell Open 0 0 -", "bucket a Open 1 1 -",
                "bucket a None 0 0 -", "tank bell None 1 1 -", "tank t None 30 30 -"]
        self.assertEqual(return_credits(rows), {"a": "bell"})

    def test_every_bucket_needs_its_own_immediate_credit(self):
        rows = ["tank t Open 27 27 -", "bucket a None 0 0 -"]
        self.assertEqual(return_credits(rows + ["tank t None 28 28 -"]), {"a": "t"})
        for invalid in ([], ["tank t None 29 29 -"], ["tank t Produced 28 28 -"],
                        ["bucket b None 0 0 -", "tank t None 28 28 -"]):
            with self.assertRaisesRegex(ValueError, "credit"):
                return_credits(rows + invalid)

    def test_resume_requires_a_loaded_worker_and_a_full_bell(self):
        amount = {"Good": "Water", "Amount": 3}
        bell = {"Inventory:Wildfire.BucketReturns": {"Storage": {"Goods": [amount]}}}
        worker = {"Wildfire.BorrowedReturn": {"Assigned": True},
                  "Inventory:Wildfire.WardenEquipment": {"Storage": {"Goods": [{"Good": "Water", "Amount": 1}]}}}
        tank = {"Inventory:Stockpile": {"Storage": {"Goods": [{"Good": "Water", "Amount": 30}]}}}
        entities = [{"Id": "bell", "Template": "Wildfire.FireBell.Folktails", "Components": bell},
                    {"Id": "worker", "Template": "BeaverAdult", "Components": worker},
                    *({"Id": str(i), "Template": "SmallTank.Folktails", "Components": tank} for i in range(4))]
        self.assertEqual(recall_opening(entities, True)[0], {"worker"})
        with self.assertRaisesRegex(ValueError, "empty bell"):
            recall_opening(entities, False)
        amount["Amount"] = 2
        with self.assertRaisesRegex(ValueError, "full bell"):
            recall_opening(entities, True)

    def test_lost_bank_fixture_changes_only_clean_wet_columns(self):
        header = b'{"WaterColumns":{"Array":"'
        trailer = b'"},"FirePhaseTicks":2}'
        data = header + b'0 1:0:0:2:1 0:0:0:3:0 3:0.42:0:4:3' + trailer
        self.assertEqual(pollute(data), header + b'0 1:0.2:0:2:1 0:0:0:3:0 3:0.42:0:4:3' + trailer)

    def test_refill_and_first_spray_can_share_a_step_but_need_both_receipts(self):
        rows = spray(3) + spray(2) + spray(1) + spray(0) + spray(3)
        self.assertEqual(verify_sprays(transfers(3, 2, 1, 0, 4, 3), rows), (5, 4))
        for ledger in (transfers(3, 2, 1, 0, 3), transfers(3, 2, 1, 0, 4)):
            with self.assertRaisesRegex(ValueError, "inventory events"):
                verify_sprays(ledger, rows)

    def test_a_paid_cloud_can_outlast_the_operator_but_cannot_overlap(self):
        rows = spray(3)
        rows[1]["present"] = "False"
        self.assertEqual(verify_sprays(transfers(3), rows), (1, 0))
        with self.assertRaisesRegex(ValueError, "overlapping"):
            verify_sprays(transfers(3, 2), rows[:2] + spray(2))
        rows[0]["present"] = "False"
        with self.assertRaisesRegex(ValueError, "Unstaffed"):
            verify_sprays(transfers(3), rows)

    def test_no_free_spray_or_top_up_while_holding_water(self):
        with self.assertRaisesRegex(ValueError, "Unexpected transfer"):
            verify_sprays("", spray(4))
        with self.assertRaisesRegex(ValueError, "inventory events"):
            verify_sprays(transfers(3), [dict(water="4", cloud="0", present="True")])
