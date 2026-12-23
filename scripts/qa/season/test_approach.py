import unittest

from approach import confirmed_sprays


POSITION = "SPRAY_POSITION tick=613 cell=1 approach=(2, 1, 4) physical=(2, 1, 4) access=(2, 1, 5)"
RECEIPT = 'wildfire_warden beaver=one phase=Returning cell=1 status="Water applied"'


class GroveApproachTests(unittest.TestCase):
    def test_spray_uses_latest_physical_position_even_when_access_differs(self):
        log = "\n".join([POSITION, POSITION.replace("613", "615"), RECEIPT])
        self.assertEqual(list(confirmed_sprays(log)), [(1, 615, "(2, 1, 4)", "(2, 1, 5)")])

    def test_entrance_cannot_substitute_for_physical_arrival(self):
        wrong = POSITION.replace("physical=(2, 1, 4)", "physical=(2, 1, 5)")
        with self.assertRaisesRegex(ValueError, "physical tile"):
            list(confirmed_sprays(wrong + "\n" + RECEIPT))

    def test_receipt_needs_its_own_observation_of_the_right_target(self):
        for lines in ([RECEIPT], [POSITION, RECEIPT, RECEIPT],
                      [POSITION, "WARDEN tick=614 phase=Returning", RECEIPT],
                      [POSITION, POSITION.replace("cell=1", "cell=2"), RECEIPT]):
            with self.subTest(lines=lines), self.assertRaisesRegex(ValueError, "physical observation"):
                list(confirmed_sprays("\n".join(lines)))
