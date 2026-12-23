from unittest import TestCase

from satchel_return import check_rebooking


class SatchelReturnTest(TestCase):
    def test_reopened_store_keeps_one_booking_through_delivery(self):
        booking = "SATCHEL held=1 stock=0\n"
        release = "SATCHEL held=0 stock=0\n"
        check_rebooking(booking + "SEASON rebooked\n" + release)
        for extra in (release + booking, booking, ""):
            with self.subTest(extra=extra), self.assertRaisesRegex(ValueError, "one booking"):
                check_rebooking(booking + extra + (release if extra else ""))
