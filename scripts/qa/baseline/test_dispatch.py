import unittest

from dispatch import verify_dispatches
from frame_clock import FireClock, Interval
from material_report import rebuild_counts


def dispatch(tick, duration):
    return (f"wildfire_timberborn_step_profile tick={tick} prepare_ms=0 dispatch_ms={duration} delivery_ms=0\n"
            f"wildfire_timberborn_dispatch_completed tick={tick} delta_count=0 elapsed_ms={duration}\n")


class DispatchTests(unittest.TestCase):
    def test_profile_and_completion_share_the_frame_checked_clock(self):
        rows = [Interval(12, 0, 4, 0)]
        log = dispatch(1, "8.499") + dispatch(2, "3.502")
        verify_dispatches(rows, log)
        for old, replacement in [
                ("dispatch_ms=8.499", "dispatch_ms=900"),
                ("elapsed_ms=8.499", "elapsed_ms=8.499e3"),
                ("elapsed_ms=8.499", "elapsed_ms=8.499 elapsed_ms=900"),
                ("tick=1 prepare", "tick=2 prepare"),
                ("dispatch_ms=3.502", "dispatch_ms=nan"),
                ("3.502", "3.503")]:
            with self.subTest(replacement=replacement), self.assertRaises(ValueError):
                verify_dispatches(rows, log.replace(old, replacement))

    def test_a_partial_or_extra_profile_cannot_supply_a_dispatch(self):
        rows = [Interval(15, 0, 4, 0)]
        log = dispatch(1, 8) + dispatch(2, 5)
        for invalid in (log.split("\n", 1)[1], log + log.splitlines()[0]):
            with self.assertRaises(ValueError):
                verify_dispatches(rows, invalid)


def sample(t, duration, gc):
    return (dispatch(t, duration) +
            f"wildfire_owned_runtime_profile tick={t} layout_reused=True advance_ms={duration-1} "
            f"capture_ms=1 reread_ms=0 membership_ms=0 plan_ms=0 gc_collections={gc}\n"
            f"wildfire_timberborn_delta_consumer_completed tick={t} started_burning=0\n"
            f"wildfire_stage_cost tick={t} capture_us=1000 capture_heap={1024*t}\n")


class CollectionTests(unittest.TestCase):
    def test_frame_and_lifecycle_counters_are_separate_and_both_exclude_heap_samples(self):
        rows = [Interval(188, 0, 2, 1), Interval(120, 2, 4, 1), Interval(15, 4, 5, 0), Interval(13, 5, 7, 0)]
        log = sample(1, 8, 0) + sample(2, 111, 1) + sample(3, 9, 1) + sample(4, 7, 0)
        result = rebuild_counts(rows, log)
        self.assertEqual(result["medianNetHeapKiB"]["reuse"]["total"], 4)
        self.assertEqual(result["collectionWindows"], dict(
            singleSteps=4, frameOnly=1, lifecycleOnly=1, both=1,
            peak=dict(tick=1, nativeTick=2, frameMs=188, dispatchMs=8, outsideDispatchMs=180,
                      frameCollections=1, lifecycleCollections=0)))

    def test_saved_step_numbers_align_with_their_heap_and_collection_frames(self):
        clock = FireClock(91, 2)
        rows = [Interval(15, 0, 1, 0, fire=clock), Interval(120, 1, 3, 1, fire=clock)]
        log = sample(92, 9, 0) + sample(93, 105, 1)
        result = rebuild_counts(rows, log + "BASELINE complete ticks=3 frames=3\n" + sample(94, 80, 0))
        self.assertEqual(result["medianNetHeapKiB"]["reuse"]["total"], 92)
        self.assertEqual(result["collectionWindows"]["peak"]["tick"], 93)
        with self.assertRaisesRegex(ValueError, "mismatch"):
            rebuild_counts(rows, log.replace("dispatch_ms=105", "dispatch_ms=1"))

    def test_a_combined_frame_is_not_assigned_to_either_dispatch(self):
        rows = [Interval(240, 0, 4, 1), Interval(14, 4, 5, 0)]
        result = rebuild_counts(rows, sample(1, 12, 0) + sample(2, 150, 1) + sample(3, 9, 0))
        self.assertEqual(result["collectionWindows"], dict(
            singleSteps=1, frameOnly=0, lifecycleOnly=0, both=0, peak=None))

    def test_stale_lifecycle_or_incomplete_counters_cannot_describe_the_frame(self):
        rows = [Interval(400, 0, 2, 1), Interval(16, 2, 4, 0)]
        log = sample(1, 376, 1) + sample(2, 5, 0)
        for old, bad in [("advance_ms=4 capture_ms=1", "advance_ms=4 capture_ms=363.903"),
                         ("gc_collections=0", "gc_collections=-1"), ("gc_collections=0", "")]:
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                rebuild_counts(rows, log.replace(old, bad))
