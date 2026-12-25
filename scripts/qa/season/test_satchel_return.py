from unittest import TestCase

from satchel_return import RECOVERY, UNIT, check_farmer, check_rebooking


class SatchelReturnTest(TestCase):
    def test_reopened_store_keeps_one_booking_through_delivery(self):
        booking = "SATCHEL held=1 stock=0\n"
        release = "SATCHEL held=0 stock=0\n"
        check_rebooking(booking + "SEASON rebooked\n" + release)
        for extra in (release + booking, booking, ""):
            with self.subTest(extra=extra), self.assertRaisesRegex(ValueError, "one booking"):
                check_rebooking(booking + extra + (release if extra else ""))

    def test_filter_only_archives_can_lack_events_but_never_ignore_recorded_changes(self):
        booking = "SATCHEL held=1 stock=0 active=False frame=10\n"
        release = "SATCHEL held=0 stock=0 active=True frame=11\n"
        check_rebooking(booking + release, filter_only=True)
        check_rebooking("SEASON end\n", filter_only=True)
        with self.assertRaisesRegex(ValueError, "one booking"):
            check_rebooking("SEASON end\n")
        for log in ("SATCHEL watching\n", booking, booking + release + booking + release):
            with self.subTest(log=log), self.assertRaisesRegex(ValueError, "one booking"):
                check_rebooking(log, filter_only=True)

    def test_return_owns_the_walk_and_only_the_deposit_slot(self):
        slot = dict(Inventory="store:Stockpile", GoodAmount=UNIT, FixedAmount=True, ConsumeGood=False)
        job = dict(Active=True, Destination=slot["Inventory"])
        manager = dict(RunningBehavior="farmer:FertilizerRecoveryRoot", RunningExecutorId="FertilizerRecoveryExecutor",
                       ReturnToBehavior=False)
        farmer = {RECOVERY: job, "GoodReserver": {"CapacityReservation": slot}, "BehaviorManager": manager}

        def check(**changes):
            check_farmer({**farmer, **changes}, "farmer", "store", "rebooked")

        check()
        for edit in (dict(ConsumeGood=True), dict(FixedAmount=False), dict(Inventory="other:Stockpile")):
            with self.subTest(edit=edit), self.assertRaisesRegex(ValueError, "reservation"):
                check(GoodReserver={"CapacityReservation": slot | edit})
        with self.assertRaisesRegex(ValueError, "reservation"):
            check(GoodReserver={"CapacityReservation": slot, "StockReservation": slot})
        for edit in (dict(ReturnToBehavior=True), dict(RunningBehavior="other:FertilizerRecoveryRoot"),
                     dict(RunningExecutorId="RemoveYieldExecutor")):
            with self.subTest(edit=edit), self.assertRaisesRegex(ValueError, "job"):
                check(BehaviorManager=manager | edit)

    def test_interruption_releases_the_slot_for_actual_work(self):
        crop = dict(Good="Kohlrabi", Amount=2)
        farmer = dict(Worker=dict(Workplace="farm"), YielderRemover=dict(ReservedYield=crop),
                      BehaviorManager=dict(RunningBehavior="farmer:YieldRemoverBehavior",
                                           RunningExecutorId="RemoveYieldExecutor", ReturnToBehavior=False))
        with self.assertRaisesRegex(ValueError, "delivery space"):
            check_farmer(farmer, "farmer", "store", "waiting")
        slot = dict(Inventory="farm:SimpleOutputInventory", GoodAmount=crop, FixedAmount=True, ConsumeGood=False)
        farmer["GoodReserver"] = dict(CapacityReservation=slot)
        check_farmer(farmer, "farmer", "store", "waiting")
        farmer["GoodReserver"]["StockReservation"] = dict(slot, Inventory="store:Stockpile", GoodAmount=UNIT)
        with self.assertRaisesRegex(ValueError, "stale return"):
            check_farmer(farmer, "farmer", "store", "end")
