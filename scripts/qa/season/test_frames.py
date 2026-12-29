import unittest

from frames import (Interval, excess_ms, flame_readbacks, flame_ticks, heap_groups, histogram, intervals,
                    long_updates, material_groups, native_groups, plan_groups, rebuild_summary, slow_stages, spacing, stages, step_times, update_breakdown)


def dispatch(tick, elapsed):
    return f"wildfire_timberborn_dispatch_completed tick={tick} elapsed_ms={elapsed}\n"


class IntervalTests(unittest.TestCase):
    trace = "frequency\t1000\n5\t10\t0\t1\t0\n6\t30\t0\t1\t2\n7\t160\t2\t2\t1\n"
    log = dispatch(11, 60) + dispatch(12, 61)

    def test_buffered_timings_require_complete_ticks_and_exclude_verbose_traces(self):
        frames = "frequency\t1000\n1\t0\t0\t0\t0\n2\t50\t2\t0\t0"
        header = "tick\tupdate\telapsed_ms\n"
        steps = header + "5\t10\t12.25\n6\t12\t5.5"
        self.assertEqual(intervals(frames, "", 4, 6, quiet=steps), [Interval(50, 2, 17.75, 0, 0)])
        for bad in (steps.replace("12.25", "nan"), steps.replace("12.25", "72.25"),
                    steps.replace("6\t", "5\t"), steps.replace("update", "bad"), header):
            with self.assertRaises(ValueError):
                intervals(frames, "", 4, 6, quiet=bad)
        with self.assertRaises(ValueError):
            intervals(frames, dispatch(5, 3), 4, 6, quiet=steps)

    def test_marks_the_ending_frame_and_sums_multiple_steps(self):
        self.assertEqual(intervals(self.trace, self.log, 10, 12),
                         [(20, 0, 0, 0, 2), (130, 2, 121, 1, 1)])

    def test_measured_phases_include_delivery_and_followups_without_counting_dispatch_twice(self):
        row = Interval(100, 1, 70, 0, 0)
        step = dict(dispatch_ms="70", prepare_ms="1", delivery_ms="3")
        post = dict(ash_sync_ms="2", ash_effects_ms="3", beavers_ms="4", completed_events_ms="1")
        rows = [row, row._replace(steps=2), row._replace(capture=2), row._replace(collections=1)]
        steps, followups = [step, {}, {}, {}, step], [post, {}, {}, {}, post]
        groups = step_times(rows, steps, followups)
        self.assertEqual(groups["opening"], [(100, 70, 14, 16, False, None)])
        self.assertEqual(groups["later"], [(100, 70, 14, 16, True, None)])
        # The range probe is part of ash effects. Removing its contribution
        # must leave the unprofiled remainder unchanged.
        measured = step_times([row], [step], [dict(post, qa_gatherer_ms="2")])
        self.assertEqual(measured["opening"], [(100, 70, 12, 16, False, 2)])
        with self.assertRaisesRegex(ValueError, "Partial Gatherer Flag"):
            step_times([row, row], [step, step], [post, dict(post, qa_gatherer_ms="0")])
        for bad in ("nan", "-1", "3.001"):
            with self.assertRaises(ValueError):
                step_times([row], [step], [dict(post, qa_gatherer_ms=bad)])
        rows[0] = row._replace(capture=1)
        self.assertNotIn("opening", step_times(rows, steps, followups))
        with self.assertRaises(ValueError):
            step_times([row], [dict(step, dispatch_ms="68")], [post])
        with self.assertRaises(ValueError):
            step_times([row], [step], [])
        for ms in ("nan", "-1", "99"):
            with self.assertRaises(ValueError):
                step_times([row], [step], [dict(post, beavers_ms=ms)])

    def test_materials_follow_isolated_steps_even_across_captures_and_combined_updates(self):
        row = Interval(110, 1, 61, 0, 0)
        base = dict(water_enter="0", water_leave="0", water_class_changed="0", other_baseline="0",
                    owner_requests="0", refreshed_baseline="True")
        rows = [row, row._replace(steps=2), row._replace(capture=1), row, row, row, row]
        plans = [base, {}, {}, {}, dict(base, water_enter="4", water_leave="1"),
                 dict(base, water_class_changed="2", owner_requests="1"),
                 dict(base, other_baseline="3"), dict(base, refreshed_baseline="False")]
        self.assertEqual(material_groups(rows, plans), {
            "refresh without handoff": [(row, 0)], "water only": [(row, 5)], "mixed": [(row, 2)],
            "other handoffs": [(row, 0)], "no handoff": [(row, 0)]})
        with self.assertRaises(ValueError):
            material_groups(rows, plans[:-1])
        with self.assertRaises(ValueError):
            material_groups([row], [dict(base, water_enter="-1")])

    def test_rebuild_summary_includes_collections_and_distinguishes_legacy_profiles(self):
        row = Interval(100, 1, 70, 1, 0)
        plan = dict(layout_reused="False", owner_requests="3", baseline_reused="True")
        rows = [row, row._replace(steps=2), row._replace(capture=1), row, row._replace(ms=80)]
        plans = [plan, {}, {}, {}, dict(plan, layout_reused="True"),
                 dict(plan, owner_requests="4", baseline_reused="False")]
        self.assertEqual(rebuild_summary(rows, plans), dict(count=2, slow=1, small=1, shared=1, median=90))
        legacy = dict(layout_reused="False", owner_requests="0")
        self.assertIsNone(rebuild_summary([row], [legacy])["shared"])
        self.assertIsNone(rebuild_summary([row], [dict(plan, layout_reused="True")])["median"])
        for invalid in [legacy, dict(plan, baseline_reused="0"), dict(plan, owner_requests="-1")]:
            with self.assertRaises(ValueError):
                rebuild_summary([row, row], [plan, invalid])
        with self.assertRaises(ValueError):
            rebuild_summary(rows, plans[:-1])

    def test_spacing_accumulates_quiet_updates_and_excludes_captures(self):
        pause = Interval(120, 1, 100, 0, 0)
        quiet = Interval(17, 0, 0, 0, 0)
        save = Interval(700, 1, 100, 2, 1)
        self.assertEqual(spacing([quiet, pause, quiet, pause, save, pause, pause]), [137, 120])

    def test_long_updates_count_the_entire_frame_and_at_most_one_collection_interval(self):
        data = [Interval(250, 0, 0, 2, 0), Interval(200, 2, 105, 2, 0),
                Interval(199, 1, 170, 1, 0), Interval(201, 1, 145, 0, 0), Interval(700, 1, 80, 0, 3)]
        self.assertEqual(long_updates(data), (3, 2, 1))
        self.assertEqual(long_updates(data, 150), (3, 3, 2))

    def test_excess_counts_only_time_beyond_the_allowance_once_per_fire_update(self):
        rows = [Interval(250, 0, 0, 2, 0), Interval(225, 2, 110, 2, 0),
                Interval(199, 1, 170, 1, 0), Interval(200, 1, 145, 0, 0), Interval(700, 1, 80, 0, 3)]
        self.assertEqual(excess_ms(rows, 200), 25)
        self.assertEqual(excess_ms(rows, 150), 174)
        self.assertEqual(excess_ms(rows, 250), 0)
        for invalid in (-1, float("nan"), float("inf")):
            with self.assertRaises(ValueError):
                excess_ms(rows, invalid)

    def test_histogram_counts_intervals_and_excludes_capture_requests(self):
        data = [Interval(24.9, 0, 0, 0, 0), Interval(25, 0, 0, 0, 0),
                Interval(100, 2, 90, 0, 0), Interval(250, 1, 120, 1, 0), Interval(700, 2, 120, 0, 3)]
        self.assertEqual(histogram(data), [[1, 1, 0, 0, 0, 0, 0], [0, 0, 0, 1, 0, 0, 1]])

    def test_distinguishes_layout_cost_without_attributing_multi_step_collections(self):
        rows = [Interval(300, 2, 240, 1, 0), Interval(120, 1, 90, 0, 2), Interval(230, 1, 210, 1, 0)]
        plan = dict(layout_change="Membership", layout_reused="False", plan_ms="75.20")
        grouped = plan_groups(rows, [{}, {}, {}, plan])
        self.assertEqual(grouped, {("Membership", True): [(230, 210, 75.2, None)]})
        with self.assertRaises(ValueError):
            plan_groups(rows, [plan])
        with self.assertRaises(ValueError):
            plan_groups(rows, [{}, {}, {}, dict(plan, layout_reused="True")])

    def test_membership_and_planning_share_one_dispatch_budget(self):
        row = Interval(100, 1, 75, 0, 0)
        plan = dict(layout_change="Harvest", layout_reused="False", membership_ms="1.5", plan_ms="45")
        timing, = plan_groups([row], [plan])["Harvest", False]
        self.assertEqual(timing.combined_ms, 46.5)
        for invalid in ("-1", "NaN", "inf", "31"):
            with self.assertRaises(ValueError):
                plan_groups([row], [dict(plan, membership_ms=invalid)])

    def test_long_update_can_include_a_shorter_dispatch(self):
        plan = dict(layout_change="None", layout_reused="True", plan_ms="3.8")
        grouped = plan_groups([Interval(202, 1, 177, 0, 0)], [plan])
        timing, = grouped["None", False]
        self.assertEqual(timing.update_ms, 202)
        self.assertEqual(timing.dispatch_ms, 177)

    def test_stage_breakdown_requires_consistent_timing_and_rebuild_scope(self):
        keys = "simulation history bindings association capture membership plan reread verify dispatch closure"
        sample = {name + "_us": 100 for name in keys.split()}
        quiet = {"layout_reused": "True"}
        rebuild = {"layout_reused": "False"}
        row = Interval(5, 1, 2, 0, 0)
        older = dict(sample, project_us=70, damage_us=80, registry_us=90, consumer_us=100)
        self.assertNotIn("handoff", stages([row], [rebuild], [older])[True][0])
        separate = dict(older, handoff_us=90)
        self.assertEqual(stages([row], [rebuild], [separate])[True][0]["handoff"], 90)
        indexed = dict(separate, index_us=60)
        self.assertEqual(stages([row], [rebuild], [indexed])[True][0]["index"], 60)
        with self.assertRaises(ValueError):
            stages([row], [quiet], [dict(sample, index_us=50)])
        with self.assertRaises(ValueError):
            stages([row], [quiet], [dict(sample, handoff_us=100)])
        self.assertEqual(stages([row], [quiet], [sample])[False][0]["plan"], 100)
        self.assertEqual(stages([row._replace(collections=1)], [quiet], [sample]), {})
        with self.assertRaises(ValueError):
            stages([row], [rebuild], [sample])
        with self.assertRaises(ValueError):
            stages([row], [quiet], [dict(sample, plan_us=1200)])

    def test_split_index_wait_is_a_separate_stage_on_rebuilds_only(self):
        row = Interval(120, 1, 90, 0, 0)
        plan = dict(layout_reused="False")
        names = ("simulation history bindings association capture membership project registry "
                 "index index_check damage consumer plan reread verify dispatch closure")
        sample = {name + "_us": 100 for name in names.split()}
        sample.update(reconcile_us=4000, index_wait_us=61000)
        self.assertEqual(slow_stages([row], [plan], [sample], minimum_ms=100)[False], {"index_wait": 1})
        serial = dict(sample, index_wait_us=0)
        self.assertEqual(stages([row], [plan], [serial])[True][0]["index_wait"], 0)
        with self.assertRaises(ValueError):
            stages([row], [plan], [dict(sample, handoff_us=5000)])
        for name in ("index", "index_wait", "index_check", "reconcile"):
            incomplete = sample.copy()
            del incomplete[name + "_us"]
            with self.assertRaises(ValueError):
                stages([row], [plan], [incomplete])

    def test_slow_stages_keep_collection_intervals_separate_and_skip_ambiguous_updates(self):
        row = Interval(200, 1, 170, 2, 0)
        plans = [dict(layout_reused="True")] * 7
        sample = dict(simulation_us=0, history_us=2000, bindings_us=0, association_us=0,
                      capture_us=92000, membership_us=1000, plan_us=1000, reread_us=3000,
                      verify_us=1000, dispatch_us=25000, closure_us=7000)
        rows = [row._replace(ms=199), row._replace(steps=2), row._replace(capture=1),
                row, row._replace(ms=300), row._replace(collections=0, dispatch_ms=201, ms=205)]
        samples = [sample, {}, {}, {}, sample, sample, dict(sample, capture_us=0)]
        groups = slow_stages(rows, plans, samples)
        self.assertEqual(groups[True], {"capture": 1, "outside_dispatch": 1})
        self.assertEqual(groups[False], {"other_dispatch": 1})
        self.assertEqual(stages(rows, plans, samples)[False][0]["capture"], 0)
        with self.assertRaises(ValueError):
            slow_stages([row], plans[:1], [dict(sample, capture_us=300000)])

    def test_stage_means_reconstruct_the_full_update_and_keep_rebuilds_separate(self):
        row = Interval(100, 1, 70, 0, 0)
        sample = dict(simulation_us=0, history_us=2000, bindings_us=0, association_us=0,
                      capture_us=20000, membership_us=1000, plan_us=1000, reread_us=3000,
                      verify_us=1000, dispatch_us=25000, closure_us=7000)
        rebuilt = dict(sample, project_us=1000, damage_us=3000, registry_us=0, consumer_us=0, handoff_us=2000)
        reuse = dict(layout_reused="True")
        rows = [row, row._replace(collections=1), row._replace(ms=102), row._replace(capture=1), row]
        groups = update_breakdown(rows, [reuse] * 4 + [dict(layout_reused="False")],
                                  [sample, {}, sample, {}, rebuilt])
        self.assertEqual(groups["reused"], (2, dict(read=23, prepare=5, step_and_closure=32,
                                                other_dispatch=10, outside_dispatch=31)))
        self.assertEqual(groups["rebuilt"][0], 1)
        self.assertEqual(groups["rebuilt"][1]["prepare"], 11)
        split = dict(rebuilt, settle_us=4000, owners_us=2000, closure_us=1000)
        plan = dict(layout_reused="False")
        self.assertEqual(update_breakdown([row], [plan], [split])["rebuilt"], groups["rebuilt"])
        for missing in ("settle_us", "owners_us"):
            with self.assertRaises(ValueError):
                stages([row], [plan], [{k: v for k, v in split.items() if k != missing}])
        self.assertEqual(sum(groups["rebuilt"][1].values()), 100)
        with self.assertRaises(ValueError):
            update_breakdown([row], [dict(layout_reused="unknown")], [sample])

    def test_object_read_is_nested_and_flames_follow_ticks_after_gaps(self):
        row = Interval(70, 1, 60, 0, 0)
        sample = dict(simulation_us=0, history_us=0, bindings_us=0, association_us=0,
                      capture_us=15000, membership_us=0, plan_us=3000, reread_us=2000,
                      verify_us=0, dispatch_us=6000, closure_us=0)
        plan = dict(layout_reused="True", native_bodies_ms="12.5", tick="40")
        rows = [row, row._replace(steps=2), row._replace(collections=1), row]
        plans = [plan, {}, {}, {}, dict(plan, tick="44", native_bodies_ms="10.5")]
        flames = flame_ticks("INCIDENT tick=40 flames=0\nINCIDENT tick=43 flames=2\nINCIDENT tick=44 flames=1")
        result = update_breakdown(rows, plans, [sample, {}, {}, {}, sample], flames)
        self.assertEqual(result["reused"][0], 2)
        self.assertEqual(result["reused"][1]["objects"], 11.5)
        self.assertEqual(result["flames"], (1, dict(objects=10.5, other_reads=6.5, prepare=3,
                                                   step_and_closure=6, other_dispatch=34, outside_dispatch=10)))
        for cost in ("nan", "-1", "15.1"):
            with self.assertRaises(ValueError):
                update_breakdown([row], [dict(plan, native_bodies_ms=cost)], [sample])
        with self.assertRaises(ValueError):
            flame_ticks("INCIDENT tick=21 flames=1\nINCIDENT tick=21 flames=0")

    def test_gpu_wait_is_nested_in_flame_dispatch_and_excludes_other_kernels(self):
        rows = [Interval(30, 1, 20, 0, 0), Interval(100, 1, 50, 1, 0)]
        plans = [dict(tick="1", layout_reused="True"), dict(tick="2", layout_reused="False")]
        sample = dict(simulation_us=0, history_us=0, bindings_us=0, association_us=0,
                      capture_us=0, membership_us=0, plan_us=0, reread_us=0,
                      verify_us=0, dispatch_us=16000, closure_us=1000)
        issue = "wildfire_timberborn_gpu_dispatch_kernel_completed kernel=SimulateFullGrid tick=1 elapsed_ms=0.02"
        read = "wildfire_timberborn_gpu_readback_completed tick=1 elapsed_ms=15.8"
        log = "\n".join([issue.replace("SimulateFullGrid", "ApplyExternalChanges"), issue, read])
        args = rows, plans, [sample, {}], {1, 2}
        self.assertEqual(flame_readbacks(log, *args), [(.02, 15.8)])
        changed = log.replace("SimulateFullGrid", "SimulateChangedFields").replace("ApplyExternalChanges", "ApplyChangedFields")
        self.assertEqual(flame_readbacks(changed, *args), [(.02, 15.8)])
        self.assertEqual(flame_readbacks("", *args), [])
        for bad in (issue, log + "\n" + read, log.replace("15.8", "16.1"), log.replace("15.8", "nan")):
            with self.assertRaises(ValueError):
                flame_readbacks(bad, *args)

    def test_native_read_keeps_verification_out_of_capture_and_splits_terrain_edits(self):
        row = Interval(40, 1, 30, 0, 0)
        plan = dict(native_projection_reused="True", native_terrain_columns_read="0", native_refreshed_bodies="0",
                    native_bodies_built="0", capture_ms="20", native_environment_ms="3", native_bodies_ms="15",
                    native_environment_verify_ms="4", native_bodies_verify_ms="1")
        edited = dict(plan, native_terrain_columns_read="2", native_projection_reused="False")
        rows = [row, row._replace(steps=2), row._replace(capture=1), row._replace(collections=1), row, row]
        refresh = dict(plan, native_refreshed_bodies="2", native_bodies_built="2")
        plans = [plan, plan, refresh, plan, plan, edited, refresh]
        groups = native_groups(rows, plans)
        with self.assertRaises(ValueError):
            native_groups(rows, [plan, plan, dict(refresh, native_refreshed_bodies="0"), *plans[3:]])
        self.assertEqual(set(groups), {("match", False), ("rebuild", True), ("refresh", False)})
        self.assertEqual(groups["match", False][0]["remainder"], 2)
        for invalid in (dict(refresh, native_bodies_built="1"), dict(plan, capture_ms="17"),
                        dict(edited, native_refreshed_bodies="1"),
                        dict(plan, native_bodies_ms="nan")):
            with self.assertRaises(ValueError):
                native_groups([row], [invalid])
        with self.assertRaises(ValueError):
            native_groups(rows, [plan])

    def test_heap_deltas_can_shrink_and_exclude_ambiguous_steps(self):
        row = Interval(40, 1, 30, 0, 0)
        plan = dict(layout_reused="True", native_projection_reused="False")
        sample = dict(capture_us=1, plan_us=2, capture_heap=123, plan_heap=-45)
        data = [row, row._replace(collections=1), row._replace(steps=2), row._replace(capture=1)]
        self.assertEqual(heap_groups(data, [plan] * 5, [sample] + [{}] * 4),
                         {("True", "False"): [dict(capture=123, plan=-45)]})
        with self.assertRaises(ValueError):
            heap_groups([row], [plan], [dict(sample, reread_us=3)])

    def test_requires_unbroken_frame_and_revision_coverage(self):
        for old, new in [("6\t30", "8\t30"), ("6\t30", "6\t10"), ("7\t160\t2", "7\t160\t1"),
                         ("6\t30\t0", "6\t30\t3"), ("1000", "0"), ("1\t2\n", "1\t4\n")]:
            with self.subTest(old=old, new=new), self.assertRaises(ValueError):
                intervals(self.trace.replace(old, new), self.log, 10, 12)

    def test_rejects_impossible_or_incomplete_dispatch_pairings(self):
        for log in [dispatch(11, 20) * 2, dispatch(11, 100) + dispatch(12, 31),
                    dispatch(11, "nan") + dispatch(12, 61)]:
            with self.subTest(log=log), self.assertRaises(ValueError):
                intervals(self.trace, log, 10, 12)
