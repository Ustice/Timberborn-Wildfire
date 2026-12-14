"""Check trial alignment and timing boundaries without native files."""
import unittest

from farm_cost import owner, timings


def step(tick, duration):
    return (f"wildfire_timberborn_dispatch_completed tick={tick} elapsed_ms={duration}\n"
            f"wildfire_owned_runtime_profile tick={tick} layout_compared=False native_projection_compared=False "
            "native_environment_ms=9 native_environment_verify_ms=8 "
            "gpu_snapshot_ms=6 capture_ms=20 reread_ms=16 verify_ms=7 closure_ms=8 gc_collections=1 layout_reused=True\n"
            f"wildfire_timberborn_delta_consumer_completed tick={tick} started_burning=0 water_changed=0\n")


class OwnerTests(unittest.TestCase):
    def test_original_owners_retain_identity(self):
        self.assertNotEqual(owner(7, {7, 8}, {}, 0), owner(8, {7, 8}, {}, 0))

    def test_new_plants_match_by_species_and_plot(self):
        def crop(x, growth):
            return {"Template": "Kohlrabi", "Components": {
                "BlockObject": {"Coordinates": {"X": x, "Y": 56, "Z": 16}},
                "Growable": {"GrowthProgress": growth}}}

        entities = {7: crop(72, .2), 8: crop(72, .2), 9: crop(73, .2), 10: crop(72, .3)}
        first = owner(7, set(), entities, 269384)
        self.assertEqual(first, owner(8, set(), entities, 269384))
        self.assertEqual(first, owner(10, set(), entities, 269384))
        entities[10]["Template"] = "Oak"
        root = owner(10, set(), entities, 269384)
        self.assertNotEqual(first, root)
        self.assertEqual(root, owner(10, set(), entities, 269384 + 2 * 16384))
        with self.assertRaises(ValueError):
            owner(10, set(), entities, 269384 + 3 * 16384)
        with self.assertRaises(ValueError):
            owner(9, set(), entities, 269384)


class TimingTests(unittest.TestCase):
    def setUp(self):
        self.log = step(1, 600) + step(2, 100) + step(3, 300)

    def test_only_the_requested_window_contributes(self):
        report = timings(self.log, 1, 3)
        self.assertEqual((200, 1, 2), (report["median"], report["over"], report["collections"]))
        self.assertEqual([6, 7, 8], report["stages"])
        self.assertEqual(36, report["reads"])
        self.assertEqual(17, report["environment"])

    def test_duplicate_cannot_cover_a_missing_stage(self):
        with self.assertRaises(ValueError):
            timings(self.log.replace("profile tick=3", "profile tick=2"), 1, 3)

    def test_reject_invalid_measurements_and_changed_workloads(self):
        for old, new in [("100", "nan"), ("100", "50"), ("layout_compared=False", "layout_compared=True"),
                         ("native_environment_ms=9", "native_environment_ms=99"),
                         ("started_burning=0", "started_burning=1"), ("gc_collections=1", "gc_collections=-1")]:
            with self.subTest(new=new), self.assertRaises(ValueError):
                timings(self.log.replace(old, new), 1, 3)


if __name__ == "__main__":
    unittest.main()
