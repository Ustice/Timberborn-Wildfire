import unittest

from frame_clock import Interval
from material_report import layout_costs
from native_read_costs import validate_reads


def report(group):
    rows, plans = zip(*group)
    return layout_costs(zip(rows, validate_reads(plans), strict=True))


class NativeReadCostTests(unittest.TestCase):
    def test_body_walk_ends_before_assembly_and_verification_belongs_to_reread(self):
        def sample(bodies, walk, **changes):
            plan = dict(layout_reused="False", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                        native_environment_ms=2, native_field_worker_ms=3, native_bodies_ms=bodies,
                        native_body_walk_ms=walk, native_environment_verify_ms=.5, native_bodies_verify_ms=3)
            return Interval(40, 0, 2, 0), dict(plan, **changes)

        # Assembly takes 1, 2 and 9 ms. Subtracting medians would give 7 ms.
        group = [sample(10, 9), sample(4, 2), sample(12, 3)]
        costs = report(group)["rebuild"]["medianMs"]
        self.assertEqual(costs, dict(capture=25, plan=1, bodies=10, environment=2, fieldWorker=3,
                                     fieldOverlapMin=1, bodyWalk=3, bodyAssembly=2,
                                     bodyVerify=3, environmentVerify=.5))
        for invalid in (sample(10, 11), sample(10, -1), sample(10, 2, native_field_worker_ms=5),
                        sample(10, 3, native_bodies_verify_ms=4.6), sample(10, float("nan"))):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                report([group[0], invalid])
        for key in ("native_body_walk_ms", "native_bodies_verify_ms", "native_environment_verify_ms", "native_bodies_ms"):
            row, plan = sample(10, 3)
            del plan[key]
            with self.subTest(missing=key), self.assertRaises(ValueError):
                report([group[0], (row, plan)])

    def test_binding_worker_overlaps_live_checks_and_both_fit_inside_the_walk(self):
        row = Interval(40, 0, 2, 0)
        plan = dict(layout_reused="True", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                    native_environment_ms=2, native_bodies_ms=15, native_body_walk_ms=9,
                    native_environment_verify_ms=.5, native_bodies_verify_ms=3, plant_worker_ms=7)
        old = report([(row, plan)])["reuse"]["medianMs"]
        self.assertEqual(old["bindingWorker"], 7)
        self.assertNotIn("bindings", old)
        split = dict(plan, native_bindings_ms=8, native_live_ms=6, native_join_tail_ms=1)
        costs = report([(row, split)])["reuse"]["medianMs"]
        self.assertEqual(costs, dict(old, bindings=8, bindingLive=6, bindingTail=1, walkOutsideBindings=1))
        for key in ("native_bindings_ms", "native_live_ms", "native_join_tail_ms", "plant_worker_ms",
                    "native_body_walk_ms"):
            bad = split.copy()
            del bad[key]
            with self.subTest(missing=key), self.assertRaises(ValueError):
                report([(row, bad)])
        for change in (dict(native_bindings_ms=10), dict(native_live_ms=7.01), dict(native_join_tail_ms=-1),
                       dict(plant_worker_ms=8.1), dict(plant_worker_ms=float("nan"))):
            with self.subTest(change=change), self.assertRaises(ValueError):
                report([(row, dict(split, **change))])
        with self.assertRaisesRegex(ValueError, "Incomplete native timing"):
            report([(row, split), (row, plan)])
        with self.assertRaises(ValueError):
            report([(row, dict(plan, plant_worker_ms=10))])

    def test_join_tail_counts_overlapping_ranges_only_once(self):
        row = Interval(40, 0, 2, 0)
        plan = dict(layout_reused="True", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                    native_environment_ms=2, native_bodies_ms=15, native_body_walk_ms=12,
                    native_environment_verify_ms=.5, native_bodies_verify_ms=3,
                    native_bindings_ms=11, native_live_ms=4, native_join_tail_ms=6)

        def costs(worker, left, right):
            reading = dict(plan, plant_worker_ms=worker, native_left=left, native_right=right)
            result = report([(row, reading)])["reuse"]["medianMs"]
            return tuple(result[k] for k in ("bindingTailRead", "bindingTailInline", "bindingTailGap", "bindingTailReturn"))

        # Live checks end at 5. The caller runs one range while the other finishes.
        self.assertEqual(costs(6, "2,8,worker", "7,10,caller"), (5, 3, 0, 1))
        self.assertEqual(costs(6, "7,10,caller", "2,8,worker"), (5, 3, 0, 1))
        self.assertEqual(costs(3, "3,6,worker", "8,10,worker"), (3, 0, 2, 1))
        self.assertEqual(costs(4, "1,5,worker", "2,3,worker"), (0, 0, 0, 6))
        self.assertEqual(costs(3, "6,9,worker", "7,8,worker"), (3, 0, 1, 2))
        self.assertEqual(costs(3, "8,11,caller", "5,8,caller"), (6, 6, 0, 0))
        # Monotonic stamps rounded independently to milliseconds with three decimals.
        self.assertEqual(costs(4.001, "1,5,worker", "5,9,caller"), (4, 4, 0, 2))

        for bad in ("nan,5,worker", "3,1,worker", "2,12,worker", "2,5,main", "1,8,worker",
                    "3,7,caller", "6,8,caller", "1,2", "1,2,worker,extra"):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                costs(4, bad, "5,9,caller")
        with self.assertRaises(ValueError):
            report([(row, dict(plan, plant_worker_ms=3, native_left="0,3,worker"))])

    def test_range_clocks_require_the_enclosing_join_including_serial_rows(self):
        row = Interval(40, 0, 2, 0)
        plan = dict(layout_reused="False", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                    native_environment_ms=2, native_bodies_ms=15, native_body_walk_ms=12,
                    native_environment_verify_ms=.5, native_bodies_verify_ms=3, plant_worker_ms=0,
                    native_left="-", native_right="-")
        with self.assertRaises(ValueError):
            report([(row, plan)])
        serial = dict(plan, native_bindings_ms=0, native_live_ms=0, native_join_tail_ms=0)
        result = report([(row, serial)])["rebuild"]["medianMs"]
        self.assertEqual(result["bindingTailRead"], 0)
        self.assertEqual(result["bindingLiveOverlap"], 0)
        self.assertEqual(result["bindingLiveBoth"], 0)
        self.assertEqual(result["walkOutsideBindings"], 12)
        with self.assertRaisesRegex(ValueError, "Missing ranges"):
            report([(row, dict(serial, plant_parallel=28))])
        older = {k: v for k, v in serial.items() if k not in ("native_left", "native_right")}
        self.assertNotIn("bindingLiveOverlap", report([(row, older)])["rebuild"]["medianMs"])
        with self.assertRaisesRegex(ValueError, "Incomplete native timing"):
            report([(row, serial), (row, older)])

    def test_field_overlap_uses_matched_steps_before_taking_medians(self):
        def sample(worker, environment):
            return Interval(40, 0, 2, 0), dict(layout_reused="True", capture_ms=20, reread_ms=1,
                                              plan_ms=1, membership_ms=0, native_bodies_ms=10,
                                              native_environment_ms=environment, native_field_worker_ms=worker)

        # Per-step lower bounds are 0, 7 and 1 ms. Subtracting the medians
        # instead would incorrectly report 3 ms of overlap.
        group = [sample(0, 5), sample(8, 1), sample(10, 9)]
        self.assertEqual(report(group)["reuse"]["medianMs"]["fieldOverlapMin"], 1)
        self.assertEqual(report([sample(1, 2)])["reuse"]["medianMs"]["fieldOverlapMin"], 0)
        with self.assertRaisesRegex(ValueError, "outside native read"):
            report([sample(14, 2)])

    def test_live_overlap_counts_only_workers_within_the_game_thread_window(self):
        row = Interval(40, 0, 2, 0)
        plan = dict(layout_reused="True", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                    native_environment_ms=2, native_bodies_ms=15, native_body_walk_ms=12,
                    native_environment_verify_ms=.5, native_bodies_verify_ms=3,
                    native_bindings_ms=11, native_live_ms=4, native_join_tail_ms=6)

        def overlap(worker, left, right):
            reading = dict(plan, plant_worker_ms=worker, native_left=left, native_right=right)
            result = report([(row, reading)])["reuse"]["medianMs"]
            return result["bindingLiveOverlap"], result["bindingLiveBoth"]

        # Live checks span [1, 5]. Count the union and intersection separately.
        self.assertEqual(overlap(4, "0,4,worker", "3,7,worker"), (4, 1))
        self.assertEqual(overlap(6, "2,8,worker", "7,10,caller"), (3, 0))
        self.assertEqual(overlap(2, "4,6,worker", "0,2,worker"), (2, 0))
        self.assertEqual(overlap(4, "2,3,worker", "1,5,worker"), (4, 1))
        self.assertEqual(overlap(3, "8,11,caller", "5,8,caller"), (0, 0))

    def test_third_range_tracks_overlap_and_tail_without_double_counting(self):
        row = Interval(40, 0, 2, 0)
        plan = dict(layout_reused="True", capture_ms=20, reread_ms=5, plan_ms=1, membership_ms=0,
                    native_environment_ms=2, native_bodies_ms=15, native_body_walk_ms=12,
                    native_environment_verify_ms=.5, native_bodies_verify_ms=3,
                    native_bindings_ms=11, native_live_ms=6, native_join_tail_ms=4,
                    plant_worker_ms=6, native_left="1,4,worker", native_middle="2,8,worker",
                    native_right="3,9,worker")
        result = report([(row, plan)])["reuse"]["medianMs"]
        self.assertEqual(result["bindingLiveOverlap"], 6)
        self.assertEqual(result["bindingLiveBoth"], 5)
        self.assertEqual(result["bindingTailRead"], 2)
        for invalid in (dict(native_middle="-"), dict(native_middle="0,8,worker"),
                        dict(native_left="7,8,caller", native_middle="8,10,caller", native_right="9,10,caller",
                             plant_worker_ms=2)):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                report([(row, dict(plan, **invalid))])
