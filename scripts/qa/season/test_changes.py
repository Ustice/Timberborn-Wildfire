import unittest

from changes import summarize


def trace():
    return """wildfire_change_probe sample=1 bodies=6 added=6 removed=0 notified=0 changed=0 missed=0 growth_only=0 silent_growth=0
wildfire_change_probe sample=2 bodies=7 added=2 removed=1 notified=2 changed=2 missed=1 growth_only=2 silent_growth=1"""


class ChangeTests(unittest.TestCase):
    def test_does_not_count_listener_installation_or_partial_growth_as_material_change(self):
        self.assertEqual(summarize(trace(), 2), dict(retained=5, arrivals=2, removals=1, notified=2, changed=2,
                                                     missed=1, growth_only=2, silent_growth=1, missed_intervals=1))

    def test_rejects_missing_samples_and_impossible_event_counts(self):
        with self.assertRaises(ValueError):
            summarize(trace(), 3)
        for before, after in [("sample=2", "sample=1"), ("removed=1", "removed=2"), ("missed=1", "missed=3"),
                              ("notified=2", "notified=4"), ("notified=2", "notified=1"),
                              ("silent_growth=1", "silent_growth=-1")]:
            with self.subTest(before=before, after=after), self.assertRaises(ValueError):
                summarize(trace().replace(before, after), 2)

    def test_shortlist_covers_a_silent_crossing_but_exposes_other_misses(self):
        initial, later = trace().splitlines()
        log = (initial + " queued=0 polled=0 crossings=0 unbound=0 candidates=0 uncovered=0 sample_us=2\n" +
               later + " queued=2 polled=3 crossings=1 unbound=1 candidates=4 uncovered=0 sample_us=8")
        result = summarize(log, 2)
        self.assertEqual((result["missed"], result["uncovered"], result["sample_us"]), (1, 0, 8))
        self.assertEqual(summarize(log.replace("uncovered=0 sample_us=8", "uncovered=1 sample_us=8"), 2)
                         ["uncovered_intervals"], 1)
        for before, after in [("polled=3", "polled=5"), ("polled=3", "polled=1"),
                              ("candidates=4", "candidates=3"), ("sample_us=2", ""),
                              ("uncovered=0", "uncovered=3")]:
            with self.subTest(before=before, after=after), self.assertRaises(ValueError):
                summarize(log.replace(before, after), 2)

    def test_full_shortlist_cannot_leave_a_change_uncovered(self):
        log = ("wildfire_change_probe sample=1 bodies=1 added=1 removed=0 notified=0 changed=0 missed=0 "
               "growth_only=0 silent_growth=0 queued=0 polled=0 crossings=0 unbound=0 candidates=0 uncovered=0 sample_us=2\n"
               "wildfire_change_probe sample=2 bodies=1 added=0 removed=0 notified=0 changed=1 missed=1 "
               "growth_only=0 silent_growth=0 queued=0 polled=1 crossings=1 unbound=0 candidates=1 uncovered=0 sample_us=8")
        self.assertEqual(summarize(log, 2)["uncovered"], 0)
        with self.assertRaisesRegex(ValueError, "Inconsistent candidate coverage"):
            summarize(log.replace("candidates=1 uncovered=0", "candidates=1 uncovered=1"), 2)
