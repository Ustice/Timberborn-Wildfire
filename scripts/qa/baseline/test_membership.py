import unittest

from material_report import membership


FIRST = dict(member_seed="True", member_count=8, member_created=0, member_deleted=0, member_added=0,
             member_removed=0, missed_added=0, missed_removed=0, rechecked_streamed_plants=0,
             native_rechecked_bodies=0, native_projection_reused="False", layout_change="FirstRead")
NEXT = dict(FIRST, member_seed="False", layout_change="None", native_projection_reused="True")


class MembershipTests(unittest.TestCase):
    def test_rechecks_without_binding_ranges_survive_the_membership_summary(self):
        # A structure can become eligible without a native creation event.
        seed = dict(FIRST, tick=51, native_left="-", native_right="-")
        added = dict(seed, tick=52, member_seed="False", member_added=1, missed_added=1, member_count=9,
                     layout_change="Membership", native_rechecked_bodies=7)
        checked = dict(added, tick=53, member_added=0, missed_added=0, native_rechecked_bodies=9,
                       native_left="0,1,worker", native_right="1,2,caller")
        serial = dict(checked, tick=54, native_left="-", native_right="-", native_rechecked_bodies=3)
        stats = membership([seed, added, checked, serial])
        self.assertEqual(stats["serialRechecks"], dict(steps=2, bodies=10, peakBodies=7, peakTick=52))
        self.assertEqual(membership([seed, dict(checked, member_count=8)])["serialRechecks"],
                         dict(steps=0, bodies=0, peakBodies=0, peakTick=None))
        inline = dict(checked, native_left="0,0,caller", native_right="0,0,caller", native_middle="0,0,caller")
        tie = dict(serial, native_rechecked_bodies=7)
        self.assertEqual(membership([seed, added, inline, tie])["serialRechecks"],
                         dict(steps=2, bodies=14, peakBodies=7, peakTick=52))
        self.assertNotIn("serialRechecks", membership([FIRST, NEXT]))
        for invalid in (NEXT, dict(added, native_right="0,1,worker"), dict(added, native_middle="0,1,worker")):
            with self.subTest(invalid=invalid), self.assertRaisesRegex(ValueError, "binding ranges"):
                membership([seed, invalid])

    def test_only_reused_bodies_can_be_confirmed_on_a_mixed_rebuild(self):
        seed = dict(FIRST, native_admitted_bodies=8, native_bodies_reused=0, native_bodies_built=8,
                    native_confirmed_bodies=0, native_mixed_plan="False", native_pure_plan="False")
        mixed = dict(NEXT, native_admitted_bodies=8, native_bodies_reused=6, native_bodies_built=2,
                     native_projection_reused="False", native_mixed_plan="True", native_pure_plan="True",
                     native_confirmed_bodies=6)
        membership([seed, mixed])
        for invalid in (dict(mixed, native_confirmed_bodies=7), dict(mixed, native_mixed_plan="False"),
                        dict(mixed, native_projection_reused="True"), dict(mixed, native_pure_plan="False"),
                        {k: v for k, v in mixed.items() if k != "native_confirmed_bodies"}):
            with self.subTest(row=invalid), self.assertRaises(ValueError):
                membership([seed, invalid])

    def test_only_admitted_bodies_contribute_to_projection_totals(self):
        seed = dict(FIRST, native_admitted_bodies=8, native_bodies_reused=0, native_bodies_built=8)
        walk = dict(NEXT, native_admitted_bodies=8, native_bodies_reused=7, native_bodies_built=1)
        rebuild = dict(walk, native_projection_reused="False", native_rechecked_bodies=5)
        self.assertEqual(membership([seed, walk, rebuild])["closing"], 8)
        for patch in (dict(native_bodies_reused=63),  # 56 extra reads on the day 452 replay.
                      dict(native_bodies_built=-1, native_bodies_reused=9),
                      dict(native_admitted_bodies=9, native_bodies_reused=8),
                      dict(native_bodies_reused=4, native_bodies_built=4)):
            with self.subTest(patch=patch), self.assertRaises(ValueError):
                membership([seed, walk, dict(rebuild, **patch)])
        with self.assertRaises(ValueError):
            membership([seed, NEXT])

    def test_tree_pairs_on_rebuild_need_both_alignment_and_standing_tree_checks(self):
        seed = dict(FIRST, native_admitted_bodies=8, native_bodies_reused=0, native_bodies_built=8,
                    native_checked_prefix=0, checked_trees=0, native_rebuild_tree_pairs=0)
        walk = dict(seed, member_seed="False", native_projection_reused="True",
                    native_bodies_reused=8, native_bodies_built=0, checked_trees=7)
        rebuild = dict(walk, native_projection_reused="False", native_checked_prefix=1,
                       native_rechecked_bodies=4, native_rebuild_tree_pairs=5)
        self.assertEqual(membership([seed, walk, rebuild])["rebuildTreePairs"], 5)
        self.assertNotIn("rebuildTreePairs", membership([FIRST, NEXT]))
        for invalid in (dict(rebuild, native_rebuild_tree_pairs=-1), dict(rebuild, checked_trees=4),
                        dict(rebuild, native_rechecked_bodies=3), dict(walk, native_rebuild_tree_pairs=1),
                        {k: v for k, v in rebuild.items() if k != "native_rebuild_tree_pairs"}):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                membership([seed, invalid])

    def test_rebuilt_crops_and_trees_share_the_verified_body_budget(self):
        seed = dict(FIRST, native_admitted_bodies=8, native_bodies_reused=0, native_bodies_built=8,
                    native_checked_prefix=0, checked_trees=0, checked_crops=0,
                    native_rebuild_tree_pairs=0, native_rebuild_crop_pairs=0)
        rebuild = dict(seed, member_seed="False", native_bodies_reused=7, native_bodies_built=1,
                       native_checked_prefix=2, native_rechecked_bodies=3, checked_trees=4, checked_crops=3,
                       native_rebuild_tree_pairs=3, native_rebuild_crop_pairs=2)
        for patch in (dict(checked_crops=1), dict(native_rebuild_crop_pairs=-1),
                      dict(native_rebuild_crop_pairs=3), dict(native_checked_prefix=1)):
            with self.subTest(patch=patch), self.assertRaises(ValueError):
                membership([seed, dict(rebuild, **patch)])
        for key in ("native_rebuild_crop_pairs", "checked_crops"):
            with self.assertRaises(ValueError):
                membership([seed, {k: v for k, v in rebuild.items() if k != key}])
        with self.assertRaises(ValueError):
            membership([{k: v for k, v in row.items() if k != "native_rebuild_crop_pairs"} for row in (seed, rebuild)])
        stats = membership([seed, rebuild])
        self.assertEqual((stats["rebuildCropPairs"], stats["rebuildTreePairs"]), (2, 3))

    def test_a_replacement_and_an_unrelated_creation_are_not_the_same(self):
        unrelated = dict(NEXT, member_created=1)
        replacement = dict(NEXT, member_added=1, member_removed=1, member_deleted=1, missed_added=1,
                           native_projection_reused="False", native_rechecked_bodies=5,
                           rechecked_streamed_plants=3, layout_change="Membership")
        result = membership([FIRST, unrelated, replacement])
        self.assertEqual((result["opening"], result["closing"]), (8, 8))
        self.assertEqual((result["changed"], result["notified"], result["unannounced"]), (1, 2, 1))
        self.assertEqual((result["eventOnly"], result["missedAdds"], result["missedRemovals"]), (1, 1, 0))
        self.assertEqual((result["membershipRebuilds"], result["fallbackSteps"], result["fallbackHits"]), (1, 1, 3))

    def test_family_changes_balance_without_plant_streaming(self):
        opening = dict(FIRST, member_changes="none")
        change = dict(NEXT, member_changes="-Crop,+Tree", member_added=1, member_removed=1,
                      member_created=1, member_deleted=1, native_projection_reused="False")
        for row in (opening, change):
            del row["rechecked_streamed_plants"]
        self.assertEqual(membership([opening, change])["families"], {"-Crop": 1, "+Tree": 1})
        for wrong in ["none", "+Tree,+Tree", "Crop,-Tree", "-Tree"]:
            with self.assertRaisesRegex(ValueError, "families"):
                membership([opening, dict(change, member_changes=wrong)])

    def test_quiet_intervals_can_change_several_existing_objects(self):
        quiet = dict(NEXT, refreshed_plants=3, refreshed_buildings=1)
        arrival = dict(quiet, member_created=1)
        report = membership([FIRST, quiet, arrival, dict(quiet, refreshed_plants=0)])["withoutLifetimeEvents"]
        self.assertEqual(report, {"intervals": 2, "plants": {"intervals": 1, "rows": 3},
                                  "buildings": {"intervals": 2, "rows": 2}})
        for bad in [NEXT, dict(quiet, refreshed_plants=9), dict(quiet, refreshed_buildings=-1)]:
            with self.assertRaisesRegex(ValueError, "refresh counts"):
                membership([FIRST, quiet, bad])

    def test_changes_can_all_be_silent(self):
        result = membership([FIRST, dict(NEXT, member_removed=2, missed_removed=2, member_count=6,
                                          native_projection_reused="False")])
        self.assertEqual(result["unannounced"], 1)
        self.assertEqual(result["notified"], 0)

    def test_incomplete_or_impossible_results_fail(self):
        for bad in [[], [NEXT], [FIRST, FIRST], [FIRST, {}], [dict(FIRST, member_deleted=1)]]:
            with self.assertRaises(ValueError):
                membership(bad)
        for patch in [dict(native_projection_reused="invalid"), dict(native_rechecked_bodies=1),
                      dict(member_count=7), dict(member_created=-1), dict(missed_added=1),
                      dict(member_added=1, member_count=9), dict(missed_removed=-1),
                      dict(member_removed=9, member_added=9, member_created=9, member_deleted=9),
                      dict(rechecked_streamed_plants=2, native_rechecked_bodies=2),
                      dict(rechecked_streamed_plants=3, native_rechecked_bodies=2, native_projection_reused="False")]:
            with self.assertRaises(ValueError):
                membership([FIRST, dict(NEXT, **patch)])
