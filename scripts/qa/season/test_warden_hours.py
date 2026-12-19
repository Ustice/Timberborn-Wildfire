import unittest

from warden_hours import check_reopened


class ReopenedWatchTests(unittest.TestCase):
    water = """SHIFT_WATER age=0 stock=0 loaded=False
SHIFT_WATER age=9 stock=5 loaded=False"""
    opening = [("0", "True", "Idle"), ("6", "False", "Idle"), ("12", "True", "Idle")]

    def test_final_closing_age_is_independent_of_the_response(self):
        # A worker can be busy or can finish a paid trip after the second shift.
        for work in ([], [("19", "True", "Fetching"), ("22", "True", "Approaching")]):
            with self.subTest(work=work):
                final = ("25", "False", "Approaching" if work else "Idle")
                self.assertEqual(check_reopened(self.water, self.opening + work + [final]), 25)

    def test_reject_an_unbroken_shift_or_unobserved_break(self):
        end = ("26", "False", "Idle")
        for phases in (self.opening, self.opening[:1] + [end], self.opening[:2] + [end],
                       self.opening[:2] + [("9", "False", "Fetching")] + self.opening[2:] + [end],
                       self.opening + [("17", "False", "Idle"), ("22", "True", "Idle"), end]):
            with self.subTest(phases=phases), self.assertRaises(ValueError):
                check_reopened(self.water, phases)

    def test_workday_change_cannot_take_credit_for_supplying_the_post(self):
        for supply in (self.water.replace("age=9", "age=12"), self.water.replace("age=9", "age=6"),
                       self.water + "\nSHIFT_WATER age=11 stock=4 loaded=True"):
            with self.subTest(supply=supply), self.assertRaisesRegex(ValueError, "delivery"):
                check_reopened(supply, self.opening + [("25", "False", "Idle")])
