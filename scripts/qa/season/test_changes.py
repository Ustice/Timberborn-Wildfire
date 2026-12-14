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
