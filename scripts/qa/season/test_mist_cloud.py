from unittest import TestCase

from mist_cloud import check_payment, check_expiry


def paid(*remaining):
    return (2 << 12) | sum(count << (2 * i) for i, count in enumerate(remaining))


class PaidMistTest(TestCase):
    def setUp(self):
        # Two deposits, plus an older pile on the first path. Slots run west.
        self.air = [0] * (50 * 50 * 5)
        east = 28 + 50 * (27 + 50 * 3)
        for i, amount in enumerate((2, 0, 0, 0, 1, 0)):
            self.air[east - i] = (amount << 9) | (5 << 12) if amount else 0
        self.air[east + 2500 - 2] = 1 << 3
        self.charge = paid(1, 2, 2, 2, 1, 2)
        self.first = dict(sample=0, state=self.charge, ash=3, water=3, smoke=1)
        self.rows = [self.first, dict(self.first, sample=1, state=self.charge - (1 << 12), smoke=0),
                     dict(self.first, sample=2, state=0, smoke=0)]

    def test_debit_and_deposits_agree_with_the_paid_save(self):
        opening = dict(sample=0, state=0, ash=1, water=4)
        spray = dict(self.first, sample=1)
        check_payment([opening, spray], self.charge, self.air)
        for edit in (dict(ash=0), dict(water=3), dict(state=1)):
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                check_payment([opening | edit, spray], self.charge, self.air)
        with self.assertRaises(ValueError):
            check_payment([opening, spray | dict(state=self.charge + 1)], self.charge, self.air)

    def test_wrong_path_or_invalid_charge_even_when_both_sides_agree(self):
        for charge in (paid(2, 1, 2, 2, 1, 2), paid(0, 2, 2, 2, 2, 2), paid(1, 3, 2, 2, 1, 1)):
            rows = [dict(self.first, state=charge), dict(self.rows[1], state=charge - (1 << 12)), self.rows[2]]
            with self.subTest(charge=charge), self.assertRaises(ValueError):
                check_expiry(rows, charge, self.air)

    def test_reload_preserves_each_slot_until_the_first_smoke_can_settle(self):
        check_expiry(self.rows, self.charge, self.air)
        for i, edit in [(0, dict(smoke=0)), (1, dict(sample=0)), (1, dict(water=2)), (1, dict(state=0)),
                        (1, dict(state=self.rows[1]["state"] - 3)), (2, dict(state=1))]:
            with self.subTest(i=i, edit=edit), self.assertRaises(ValueError):
                check_expiry(self.rows[:i] + [self.rows[i] | edit] + self.rows[i+1:], self.charge, self.air)
        with self.assertRaises(ValueError):
            check_expiry(self.rows[:-1], self.charge, self.air)
