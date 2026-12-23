import unittest

from injury import check_response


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
