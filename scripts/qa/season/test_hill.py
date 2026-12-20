from unittest import TestCase

from hill import pollute, tank_returns, verify_sprays


def spray(remaining):
    return [dict(water=str(remaining), cloud=str(age << 12), present="True") for age in (2, 1, 0)]


def transfers(*levels):
    return "\n".join(f"HILL transfer=None water={n}" for n in levels)


class HillsideTest(TestCase):
    def test_unrelated_tank_refills_cannot_account_for_another_bucket(self):
        rows = ["tank t Open 30 26 -", "tank t None 26 26 -", "bucket a None 0 0 -",
                "tank t None 27 27 -", "bucket b None 0 0 -", "tank t None 30 30 -"]
        self.assertEqual(tank_returns(rows), 1)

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
