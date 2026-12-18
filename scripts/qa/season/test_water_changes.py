import unittest

from water_changes import summarize


def sample(n, *, events=0, comparable=1, changed=0, liquid=1):
    return f"""wildfire_change_probe sample={n} bodies=2 added={2 if n == 1 else 0} removed=0 notified=0 changed=0 missed=0 growth_only=0 silent_growth=0 queued={events} polled=0 crossings=0 unbound=0 candidates={events} uncovered=0 sample_us=8
wildfire_water_probe tick={n + 10} comparable={comparable} changed={changed} soil=2 liquid={liquid} wet=3 arrivals=1 pending=0 commands=2 soil_us={n} water_us=20
"""


class WaterChangeTests(unittest.TestCase):
    def test_counts_changes_even_with_no_body_events_or_net_volume_change(self):
        log = sample(1, comparable=0) + sample(2, changed=1) + sample(3, events=1) + sample(4, comparable=0)
        result = summarize(log, 4)
        self.assertEqual((result["changes"], result["comparable"], result["quiet"], result["quiet_changes"],
                          result["quiet_commands"]), (1, 2, 1, 1, 1))
        self.assertEqual((result["median_read_us"], result["wet_arrivals"], result["commands"]), (23, 4, 8))

    def test_plan_measurement_is_distinct_from_read_only_trials(self):
        log = sample(1, comparable=0) + sample(2)
        self.assertIsNone(summarize(log, 2)["median_read_plan_us"])
        self.assertEqual(summarize(log.replace("water_us=20", "water_us=20 plan_us=7"), 2)["median_read_plan_us"], 29)
        with self.assertRaises(ValueError):
            summarize(log.replace("water_us=20", "water_us=20 plan_us=7", 1), 2)

    def test_rejects_unpaired_or_inconsistent_readings(self):
        log = sample(1, comparable=0) + sample(2)
        for old, new in [("tick=12", "tick=14"), ("tick=11", "tick=12"), ("arrivals=1", "arrivals=4"),
                         ("comparable=0", "comparable=1"), ("water_us=20", ""), ("soil=2", "soil=2 soil=2"),
                         ("liquid=1", "liquid=0"), ("wildfire_water_probe", "missing")]:
            with self.subTest(old=old, new=new), self.assertRaises(ValueError):
                summarize(log.replace(old, new, 1), 2)
        with self.assertRaises(ValueError):
            summarize(sample(1, comparable=0) + sample(2, changed=1, comparable=0), 2)
