import unittest

from recovery import check_return


class WardenRecoveryTests(unittest.TestCase):
    def setUp(self):
        self.rows = [dict(tick=i, id="worker", points=points, critical=str(points < 0), recovery=phase,
                          phase="Idle", equipment=f"{stock},0,0")
                     for i, (points, phase, stock) in enumerate([
                         (-.1, "Idle", 1), (0, "Idle", 1), (0, "Returning", 1), (0, "Idle", 0)])]
        self.receipts = [("worker", "storage", "1")]

    def test_retains_charge_through_injury_and_returns_afterward(self):
        check_return(self.rows, self.receipts)

    def test_rejects_unverified_duplicate_or_foreign_delivery(self):
        for receipts in ([], self.receipts * 2, [("other", "storage", "1")], [("worker", "storage", "2")]):
            with self.subTest(receipts=receipts), self.assertRaises(ValueError):
                check_return(self.rows, receipts)

    def test_protects_recovery_and_requires_a_walk_with_water(self):
        for i, change in [(0, dict(recovery="Returning")), (1, dict(equipment="0,0,0")),
                          (2, dict(recovery="Idle")), (2, dict(critical="True")),
                          (2, dict(phase="Applying")), (3, dict(equipment="1,0,0"))]:
            rows = self.rows.copy()
            rows[i] = rows[i] | change
            with self.subTest(i=i, change=change), self.assertRaises(ValueError):
                check_return(rows, self.receipts)
