import unittest

from rest import audit, KERNEL, PROOF, REST, WETNESS, WETNESS_PROOF, MATERIAL


def fixture(verify=False):
    lines = []
    for tick in (1, 2):
        matched = tick == 1
        if matched:
            lines.append(f"{PROOF if verify else REST} tick={tick}")
        if verify or not matched:
            lines.append(f"{KERNEL} kernel=SimulateFullGrid tick={tick}")
        lines.append(f"wildfire_timberborn_dispatch_completed tick={tick} delta_count={tick-1}")
        lines.append(f"wildfire_owned_runtime_profile tick={tick} native_pure_plan={matched} "
                     f"layout_reused={matched} native_projection_reused={matched} native_full_audit={verify or not matched}")
    return "\n".join(lines)


class TestRest(unittest.TestCase):
    def test_plant_stream_distinguishes_reused_walks_from_fallbacks(self):
        from rest import plant_stream

        row = dict(native_projection_reused="True", native_paired_plants="11",
                   streamed_plants="7", notified_plants="1", inspected_plants="2")
        fallback = dict(row, native_projection_reused="False", native_paired_plants="0")
        self.assertIsNone(plant_stream([dict(native_paired_plants="50")]))
        self.assertEqual(plant_stream([row, fallback, row]),
                         dict(paired=22, reused=14, notified=2, inspected=4, fallback_hits=7))
        for bad in [{}, dict(row, inspected_plants="-1"), dict(row, native_projection_reused="unknown"),
                    dict(row, native_paired_plants="9"), dict(row, notified_plants="5")]:
            with self.assertRaises(ValueError):
                plant_stream([row, bad])

    def test_worker_uses_only_guarded_rebuilds_and_cannot_overlap_more_than_its_duration(self):
        from rest import damage_workers

        job = dict(layout_reused="False", native_pure_plan="True", worker_ms="7", overlap_ms="4")
        quiet = dict(job, layout_reused="True", worker_ms="0", overlap_ms="0")
        self.assertIsNone(damage_workers([{}]))
        self.assertEqual(damage_workers([job, quiet, dict(job, overlap_ms="0")]), [(7, 4), (7, 0)])
        for invalid in [{}, dict(job, layout_reused="True"), dict(job, native_pure_plan="False"),
                        dict(job, overlap_ms="8"), dict(job, worker_ms="inf"), dict(job, overlap_ms="nan"),
                        dict(job, overlap_ms="-1"), dict(quiet, layout_reused="False")]:
            with self.assertRaises(ValueError):
                damage_workers([job, invalid])

    def test_field_coordinates_are_independent_and_require_complete_profiles(self):
        from check import summarize_geometry

        both = dict(native_soil_geometry_reused="True", native_water_geometry_reused="True")
        water = dict(both, native_soil_geometry_reused="False")
        self.assertEqual(summarize_geometry([both, water]), (1, 2))
        self.assertIsNone(summarize_geometry([{}, {}]))
        for invalid in [{}, dict(native_water_geometry_reused="True"), dict(both, native_water_geometry_reused="1")]:
            with self.assertRaises(ValueError):
                summarize_geometry([invalid, both])

    def test_paired_plants_include_refreshed_bodies_and_never_survive_rebuilds(self):
        from check import summarize_paired_plants

        def row(reused, paired):
            return dict(native_projection_reused=str(reused), native_paired_plants=str(paired),
                        native_bodies_reused="3", native_bodies_built="1")

        self.assertEqual(summarize_paired_plants([row(True, 4), row(False, 0), row(True, 2)]), (2, 6, 4))
        for invalid in [row(False, 1), row(True, -1), row(True, 5), {}]:
            with self.assertRaises(ValueError):
                summarize_paired_plants([invalid])

    def test_checked_prefix_can_only_count_verified_bodies_during_a_rebuild(self):
        from check import summarize_prefixes

        def row(reused, prefix):
            return dict(native_projection_reused=str(reused), native_checked_prefix=str(prefix),
                        native_bodies_reused="5")

        self.assertEqual(summarize_prefixes([row(True, 0), row(False, 2), row(False, 5)]), (2, 7, 5))
        for invalid in [row(True, 2), row(False, -1), row(False, 6)]:
            with self.assertRaises(ValueError):
                summarize_prefixes([invalid])

    def test_direct_rechecks_and_already_read_prefixes_cannot_double_count_bodies(self):
        from check import summarize_prefixes

        row = dict(native_projection_reused="False", native_checked_prefix="2",
                   native_rechecked_bodies="3", native_bodies_reused="5")
        self.assertEqual(summarize_prefixes([row]), (1, 2, 2))
        for invalid in [dict(row, native_rechecked_bodies="4"), dict(row, native_rechecked_bodies="-1"),
                        dict(row, native_checked_prefix="0", native_projection_reused="True"),
                        {k: v for k, v in row.items() if k != "native_rechecked_bodies"}]:
            with self.assertRaises(ValueError):
                summarize_prefixes([row, invalid])

    def test_refreshes_exclude_rebuilds_and_agree_with_new_body_counts(self):
        from check import summarize_refreshes
        def row(reused, built, refreshed):
            return dict(native_projection_reused=str(reused), native_bodies_built=str(built),
                        native_refreshed_bodies=str(refreshed))
        sample = [row(True, 2, 2), row(False, 3, 0), row(True, 0, 0), row(True, 1, 1)]
        self.assertEqual(summarize_refreshes(sample), (2, 3, 2))
        for invalid in [row(True, 1, 0), row(False, 1, 1), row(True, -1, -1)]:
            with self.assertRaises(ValueError):
                summarize_refreshes([invalid])

    def test_rebuilt_layout_requires_freshly_matched_bodies_for_mixed_validation(self):
        log = fixture().replace("layout_reused=True native_projection_reused=True",
                                "layout_reused=False native_projection_reused=False "
                                "native_mixed_plan=True native_bodies_reused=2")
        self.assertEqual(audit(log, 0, 2)["matched_plans"], 1)
        for changed in (log.replace("native_bodies_reused=2", "native_bodies_reused=0"),
                        log.replace("native_mixed_plan=True", "native_mixed_plan=False"),
                        log.replace("native_pure_plan=True", "native_pure_plan=False")):
            with self.assertRaises(ValueError):
                audit(changed, 0, 2)

    def test_confirmed_bindings_require_a_matched_body_in_the_same_mixed_walk(self):
        self.assertIsNone(audit(fixture(), 0, 2)["confirmed_bodies"])
        log = fixture().replace("layout_reused=True native_projection_reused=True",
                                "layout_reused=False native_projection_reused=False "
                                "native_mixed_plan=True native_bodies_reused=2 native_confirmed_bodies=1")
        log = log.replace("native_pure_plan=False", "native_pure_plan=False native_confirmed_bodies=0")
        self.assertEqual(audit(log, 0, 2)["confirmed_bodies"], 1)
        for invalid in (log.replace("confirmed_bodies=1", "confirmed_bodies=3"),
                        log.replace("native_confirmed_bodies=0", ""),
                        log.replace("confirmed_bodies=0", "confirmed_bodies=1")):
            with self.assertRaises(ValueError):
                audit(invalid, 0, 2)

    def test_production_and_verification_cover_the_same_ticks(self):
        self.assertEqual(audit(fixture(), 0, 2)["stationary"], 1)
        self.assertEqual(audit(fixture(True), 0, 2, True)["verified_predictions"], 1)
        with self.assertRaises(ValueError):
            audit(fixture(), 0, 2, True)

    def test_wetness_requires_input_kernel_and_exact_deltas_with_full_shader_only_during_audit(self):
        full = f"{KERNEL} kernel=SimulateFullGrid tick=2"
        apply = f"{KERNEL} kernel=ApplyExternalChanges tick=2"
        for verify in (True, False):
            event = WETNESS_PROOF if verify else WETNESS
            trial = fixture(verify).replace(full, f"{apply}\n{event} tick=2 count=1")
            if verify:
                trial += "\n" + full
            result = audit(trial, 0, 2, verify)
            changed = trial.replace("SimulateFullGrid", "SimulateChangedFields").replace("ApplyExternalChanges", "ApplyChangedFields")
            self.assertEqual(audit(changed, 0, 2, verify), result)
            self.assertEqual(result["verified_wetness" if verify else "wetness"], 1)
            self.assertEqual(result["wetness_deltas"], 1)
            for invalid in (trial.replace(apply, ""), trial.replace("count=1", "count=0"),
                            trial.replace("delta_count=1", "delta_count=2"),
                            trial + "\nINCIDENT tick=2 smoke=1 heat=0 flames=0",
                            trial.replace(full, "") if verify else trial + "\n" + full):
                with self.assertRaises(ValueError):
                    audit(invalid, 0, 2, verify)

    def test_material_edits_require_exact_planned_cell_count_even_without_burn_deltas(self):
        trial = fixture().replace(f"{KERNEL} kernel=SimulateFullGrid tick=2",
                                  f"{KERNEL} kernel=ApplyExternalChanges tick=2\n{MATERIAL} tick=2 count=0 materials=4")
        trial = trial.replace("delta_count=1", "delta_count=0")
        trial += " water_enter=1 water_leave=1 water_class_changed=1 other_baseline=0 owner_requests=1"
        result = audit(trial, 0, 2)
        self.assertEqual(result["material"], 1)
        self.assertEqual(result["material_cells"], 4)
        self.assertEqual(result["wetness"], 0)
        with self.assertRaises(ValueError):
            audit(trial.replace("materials=4", "materials=3"), 0, 2)

    def test_reject_gaps_overlap_false_rest_and_wrong_audit_scope(self):
        log = fixture()
        for changed in (
            log.replace(REST, "unknown"),
            log + f"\n{KERNEL} kernel=SimulateFullGrid tick=1",
            log + "\nINCIDENT tick=1 heat=1 smoke=0 flames=0",
            log.replace("delta_count=0", "delta_count=2"),
            log.replace("native_projection_reused=True", "native_projection_reused=False"),
            log.replace("native_full_audit=True", "native_full_audit=False"),
            log.replace("native_pure_plan=True", "stationary_reconciled=True native_pure_plan=True"),
        ):
            with self.assertRaises(ValueError):
                audit(changed, 0, 2)
