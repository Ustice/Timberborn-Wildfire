import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from foam import check_trip
from grove import SITES
from primer import paired_arm, schedules, spray_stops, trial


class PrimerTest(unittest.TestCase):
    def test_five_hits_do_not_imply_a_primed_tank(self):
        lines = []
        for n, cell in enumerate(SITES):
            lines.extend([
                f'wildfire_warden beaver=one phase=Returning cell={cell} status="Water applied"',
                f"wildfire_timberborn_runtime_dispatched tick={2*n} input=true",
                f"WARDEN tick={2*n} staff=1 reason=Applied panel=label",
                f"WARDEN tick={2*n+1} staff=1 reason=None panel=label",
            ])
        log = "\n".join(lines)
        self.assertEqual(check_trip(log, "one", SITES[0], SITES, primed=False), list(SITES))
        with self.assertRaisesRegex(ValueError, "unexpected cartridge"):
            check_trip(log, "one", SITES[0], SITES, primed=True)

    def test_immediate_reaim_needs_a_loaded_worker_and_distinct_commitments(self):
        log = '\n'.join([
            'wildfire_warden beaver=one phase=Retargeting cell=1 status="Foam applied"',
            "wildfire_timberborn_runtime_dispatched tick=612 input=true",
            "WARDEN tick=612 staff=1 phase=Applying loaded=True reason=None",
            "WARDEN tick=613 staff=1 phase=AwaitingApplication loaded=True reason=None",
            'wildfire_warden beaver=one phase=Returning cell=2 status="Water applied"',
            "wildfire_timberborn_runtime_dispatched tick=614 input=true",
        ])

        def check(lines):
            return check_trip(lines, "one", 1, (1, 2), primed=True)

        self.assertEqual(check(log), [1, 2])
        for invalid in ("Fetching", "Idle", "Returning"):
            with self.assertRaisesRegex(ValueError, "same tank"):
                check(log.replace("phase=Applying", "phase=" + invalid))
        with self.assertRaisesRegex(ValueError, "same tank"):
            check(log.replace("loaded=True", "loaded=False", 1))
        with self.assertRaisesRegex(ValueError, "discharge count"):
            check(log.replace("tick=614", "tick=612"))

    def test_follow_up_compares_physical_stops_at_the_last_pre_spray_step(self):
        log = ("SPRAY_POSITION tick=611 cell=1 approach=(2, 1, 4) physical=(2, 1, 4) access=(2, 1, 5)\n"
               "SPRAY_POSITION tick=613 cell=2 approach=(2, 1, 4) physical=(2, 1, 4) access=(2, 1, 3)")
        self.assertEqual(spray_stops(log, [612, 614], [1, 2]), ["(2, 1, 4)"] * 2)
        with self.assertRaisesRegex(ValueError, "Missing physical"):
            spray_stops(log, [612, 615], [1, 2])
        offset = log.replace("physical=(2", "physical=(2.1", 1)
        self.assertEqual(spray_stops(offset, [612, 614], [1, 2])[0], "(2.1, 1, 4)")

    def test_four_water_control_preserves_the_first_four_plain_trips(self):
        water = list(zip((15, 27, 37, 49, 61), SITES))
        foam = list(zip((15, 18, 28, 38, 50), (SITES[0], *reversed(SITES[1:]))))
        plans = schedules(foam, water)
        self.assertEqual(plans["four"], water[:-1])
        self.assertEqual(plans["omit"], [foam[0], *foam[2:]])
        self.assertEqual(plans["water"][-1], (61, SITES[-1]))
        with self.assertRaisesRegex(ValueError, "opening spray"):
            schedules([(14, SITES[0]), *foam[1:]], water)
        with self.assertRaisesRegex(ValueError, "oak targets"):
            schedules([*foam[:-1], foam[0]], water)

    def test_matched_trips_exclude_haze_and_extra_nozzle_checkpoints(self):
        with TemporaryDirectory() as directory:
            folder = Path(directory)
            marker = folder / "warden-pair"
            marker.write_text("plain")
            self.assertFalse(paired_arm(folder, ""))
            with self.assertRaisesRegex(ValueError, "intervention"):
                paired_arm(folder, "WARDEN_HAZE revision=83")
            with self.assertRaisesRegex(ValueError, "Mixed historical"):
                trial(folder, folder / "other")
            marker.write_text("primed")
            with self.assertRaisesRegex(ValueError, "supply"):
                paired_arm(folder, "")
            (folder / "warden-foam").write_text("1")
            supplied = "FOAM supplied=1"
            self.assertTrue(paired_arm(folder, supplied))
            for name in ("warden-haze", "primed.timber", "second.timber", "foam-batch"):
                (folder / name).touch()
                with self.assertRaisesRegex(ValueError, "intervention"):
                    paired_arm(folder, supplied)
                (folder / name).unlink()
