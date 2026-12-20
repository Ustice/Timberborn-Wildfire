import unittest

from vent import count_smoke, outlet_contact, response


def trip():
    def sample(phase, fire, water, loaded=False, reason="None"):
        return dict(phase=phase, fire=str(fire), water=str(water), loaded=str(loaded), reason=reason, risk="0")
    return [
        sample("Idle", 0, 5),
        sample("Fetching", 3, 5),
        sample("Returning", 3, 4, True, "UnsafeRoute"),
        sample("Applying", 3, 4, True),
        sample("Returning", 0, 4, False, "Applied"),
        sample("Idle", 0, 5, False, "Complete"),
    ]


class VentTest(unittest.TestCase):
    def test_loaded_replan_is_not_a_spray(self):
        self.assertEqual(response(trip()), dict(spray=4, idle=5, blocked=1, exposed=0))

    def test_reject_unpaid_or_reloaded_shot(self):
        samples = trip()
        samples[2]["water"] = "5"
        with self.assertRaisesRegex(ValueError, "debit"):
            response(samples)
        samples = trip()
        samples[4]["loaded"] = "True"
        with self.assertRaisesRegex(ValueError, "paid spray"):
            response(samples)

    def test_foam_retains_the_last_water_through_the_first_impact(self):
        samples = trip()
        for s in samples:
            s["water"] = str(int(s["water"]) - 4)
        samples.insert(4, dict(samples[4], phase="Retargeting", loaded="True"))
        self.assertEqual(response(samples, initial=1, foam=True)["spray"], 5)
        with self.assertRaisesRegex(ValueError, "Missed oak"):
            response(samples, initial=1)
        samples[4]["water"] = "1"
        with self.assertRaisesRegex(ValueError, "debit"):
            response(samples, initial=1, foam=True)

    def test_reject_missing_return(self):
        with self.assertRaisesRegex(ValueError, "unfinished"):
            response(trip()[:-1])

    def test_track_displaced_smoke_separately(self):
        empty = "0,0,0,0,0,0,0"
        street = dict(smoke=empty, grades=empty, risks=empty, verge="0,0")
        pulse = dict(smoke="0,0,3,0,0,0,0", grades="0,0,5,0,0,0,0", risks="0,0,3,0,0,0,0", verge="0,0")
        outlet = dict(street, verge="1,5")
        self.assertEqual(count_smoke([street, pulse, outlet], True), ([0, 0, 1, 0, 0, 0, 0], 1))
        with self.assertRaisesRegex(ValueError, "outlet"):
            count_smoke([street, pulse, dict(outlet, verge="1,1")], True)
        with self.assertRaisesRegex(ValueError, "Missing pulse"):
            count_smoke([street, street], True)
        with self.assertRaisesRegex(ValueError, "Unmatched dose"):
            count_smoke([dict(pulse, smoke="0,0,4,0,0,0,0")], True)

    def test_distinguish_smoke_arrival_from_walking_into_smoke(self):
        contact = dict(phase="Returning", x="63.5", y="58.2", z="16", tick="20", risk="3", verge="1,5")
        before = dict(contact, step="19", elapsed="12", risk="0")
        after = dict(before, step="20", elapsed="13", y="60.5")
        self.assertEqual(outlet_contact([contact], [before, after]), 20)
        for change in (dict(risk="3"), dict(y="57.5"), dict(elapsed="11")):
            with self.assertRaises(ValueError):
                outlet_contact([contact], [dict(before, **change), after])
        with self.assertRaises(ValueError):
            outlet_contact([contact], [before, dict(after, risk="3")])
