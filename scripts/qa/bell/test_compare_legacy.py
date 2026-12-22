from unittest import TestCase

from compare_legacy import startup


class LegacyStartupTest(TestCase):
    def test_matching_logs_cannot_hide_a_missing_import_or_double_registration(self):
        snapshot = "wildfire_timberborn_world_import_entity_snapshot entity_count=932"
        registered = "wildfire_timberborn_burn_damage_targets_registered targets=795"
        imported = "wildfire_timberborn_runtime_initialize_started total_sources=7231"
        ready = "wildfire_timberborn_runtime_initialize_completed status=ready"
        events = [snapshot, registered, imported, ready]
        self.assertEqual(startup("\nUnity output\n".join(events)), events)

        for lines in (
            [snapshot, registered, ready],
            [snapshot, registered, registered, imported, ready],
            [*events, "wildfire_timberborn_burn_damage_targets_registered targets=796",
             "wildfire_native_damage_membership_refreshed targets=796"],
            [*events, ready],
            [*events, "wildfire_owned_runtime_initialized origin=saved_world"],
            [*events[:-1], ready.replace("ready", "failed")],
        ):
            with self.subTest(lines=lines), self.assertRaises(ValueError):
                startup("\n".join(lines))
