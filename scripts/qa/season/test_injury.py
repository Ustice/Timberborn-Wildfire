import unittest

from injury import check_refills, check_response, check_tank_return


class ReplacementRefillTests(unittest.TestCase):
    def setUp(self):
        self.claim = {"Inventory": "post:Wildfire.WardenStation", "GoodAmount": {"Good": "Water", "Amount": 1},
                      "FixedAmount": True, "ConsumeGood": False}
        self.worker = {"Worker": {"Workplace": "post"}, "GoodReserver": {"StockReservation": self.claim},
                       "Wildfire.WardenExecutor": {"Station": "post:WardenStation", "Phase": 1}}
        stock = {"Storage": {"Goods": [{"Good": "Water", "Amount": 4}]}}
        self.entities = [
            {"Template": "Wildfire.WardenStation.IronTeeth", "Id": "post",
             "Components": {"Inventory:Wildfire.WardenStation": stock}},
            {"Template": "BeaverAdult", "Id": "replacement", "Components": self.worker},
        ]

    def test_station_and_reserved_water_must_agree_with_the_replacement(self):
        check_refills(self.entities, "patient", "4,1,0")
        for reading in ("3,1,0", "4,0,0"):
            with self.assertRaises(ValueError):
                check_refills(self.entities, "patient", reading)
        with self.assertRaises(ValueError):
            check_refills(self.entities, "replacement", "4,1,0")
        self.worker.clear()
        check_refills(self.entities, "patient", "4,0,0")
        with self.assertRaises(ValueError):
            check_refills(self.entities, "patient", "4,1,0")

    def test_reject_other_jobs_and_other_claims_on_the_same_stock(self):
        for key, value in (("FixedAmount", False), ("ConsumeGood", True),
                           ("GoodAmount", {"Good": "Water", "Amount": 2})):
            self.worker["GoodReserver"] = {"StockReservation": {**self.claim, key: value}}
            with self.assertRaises(ValueError):
                check_refills(self.entities, "patient", "4,1,0")
        self.worker["GoodReserver"] = {"StockReservation": self.claim}
        self.worker.pop("Wildfire.WardenExecutor")
        with self.assertRaises(ValueError):
            check_refills(self.entities, "patient", "4,0,0")


class WardenInjuryTests(unittest.TestCase):
    def log(self):
        return "\n".join(
            f"WARDEN_INJURY tick={tick} stage={stage} id=resident phase={phase} "
            f"employed={stage == 'before'} assigned={stage == 'before'} "
            f"points={points} critical={points < 0} station=4,0,1 equipment=1,0,0"
            for tick, stage, phase, points in (
                (610, "before", "Approaching", 0), (610, "after", "Approaching", -.25),
                (611, "follow", "Returning", -.25), (613, "follow", "Idle", -.249)))

    def test_accepts_interruption_and_retained_water(self):
        self.assertEqual(len(check_response(self.log())), 4)

    def test_injury_ends_employment_before_the_native_executor_releases_gear(self):
        # The injury callback can leave the approach running until the next tick.
        lines = self.log().splitlines()
        log = "\n".join(line + " recovery=Idle " + ("owner=Station gear=True" if i < 2 else "owner=Other gear=False")
                        for i, line in enumerate(lines))
        check_response(log)
        for old, new in (("gear=True", "gear=False"), ("owner=Other", "owner=Station"),
                         ("owner=Station", "owner=Other"), ("gear=False", "gear=True"),
                         ("gear=True", ""), ("owner=Other", "")):
            with self.subTest(change=new), self.assertRaises(ValueError):
                check_response(log.replace(old, new, 1))

    def test_saved_water_must_keep_its_tank_assignment_until_delivered(self):
        for assigned in (True, False):
            binding = {"Assigned": assigned, "WardenTank": assigned}
            check_tank_return({"Wildfire.BorrowedReturn": binding}, assigned)
            for key in binding:
                with self.subTest(assigned=assigned, key=key), self.assertRaises(ValueError):
                    check_tank_return({"Wildfire.BorrowedReturn": binding | {key: not assigned}}, assigned)

    def test_injury_must_end_the_job_and_release_the_station(self):
        log = self.log()
        with self.assertRaisesRegex(ValueError, "employment"):
            check_response(log.replace("employed=False", "employed=True", 1))
        returning = "phase=Returning employed=False assigned=False"
        with self.assertRaisesRegex(ValueError, "station"):
            check_response(log.replace(returning, "phase=Returning employed=True assigned=True"))

    def test_rejects_changed_resident_lost_water_repeated_injury_and_continued_delivery(self):
        for old, new in (("id=resident", "id=other"), ("equipment=1", "equipment=0"),
                         ("stage=follow", "stage=after"), ("Returning", "Applying"),
                         ("Idle", "Returning"), ("station=4,0,1", "station=4,1,1"),
                         ("points=-0.249", "points=-0.5")):
            with self.subTest(mutation=new), self.assertRaises(ValueError):
                check_response(self.log().replace(old, new, 1))
