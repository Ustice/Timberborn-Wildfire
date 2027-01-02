import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from foam import check_trip
from grove import SITES
from primer import paired_arm, same_build, schedules, spray_stops, trial
from warden_sprays import station_draws


class PrimerTest(unittest.TestCase):
    def test_five_hits_do_not_imply_a_primed_tank(self):
        lines = []
        for n, cell in enumerate(SITES):
            lines.extend([
                f"WARDEN tick={2*n} staff=1 stock={4-n} fetching=False phase=Applying loaded=True reason=None status=Responding",
                f'wildfire_warden beaver=one phase=Returning cell={cell} status="Water applied"',
                f"wildfire_timberborn_runtime_dispatched tick={2*n} input=true",
                f"WARDEN tick={2*n} staff=1 stock={4-n} fetching=False phase=Returning loaded=False reason=Applied panel=label",
            ])
        log = "\n".join(lines)
        self.assertEqual(check_trip(log, "one", SITES[0], SITES, primed=False), list(SITES))
        for bad in (log.replace("stock=3", "stock=2", 1),
                    log.replace("loaded=True", "loaded=False", 1),
                    log.replace("stock=1", "stock=0")):
            with self.assertRaisesRegex(ValueError, "station draw"):
                check_trip(bad, "one", SITES[0], SITES, primed=False)
        with self.assertRaisesRegex(ValueError, "unexpected cartridge"):
            check_trip(log, "one", SITES[0], SITES, primed=True)

    def test_immediate_reaim_needs_a_loaded_worker_and_distinct_commitments(self):
        log = '\n'.join([
            'wildfire_warden beaver=one phase=Retargeting cell=1 status="Foam applied"',
            "wildfire_timberborn_runtime_dispatched tick=612 input=true",
            "WARDEN tick=612 staff=1 stock=4 fetching=False phase=Applying loaded=True reason=None status=Responding",
            "WARDEN tick=613 staff=1 stock=4 fetching=False phase=AwaitingApplication loaded=True reason=None status=Responding",
            'wildfire_warden beaver=one phase=Returning cell=2 status="Water applied"',
            "wildfire_timberborn_runtime_dispatched tick=614 input=true",
            "WARDEN tick=614 staff=1 stock=4 fetching=False phase=Returning loaded=False reason=Applied status=Responding",
        ])

        def check(lines):
            return check_trip(lines, "one", 1, (1, 2), primed=True)

        self.assertEqual(check(log), [1, 2])
        with self.assertRaisesRegex(ValueError, "station draw"):
            check(log.replace("stock=4", "stock=5", 1))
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

    def test_reignition_keeps_the_refill_in_the_full_water_replay_only(self):
        foam = list(zip((8, 10, 20, 30, 42), SITES))
        water = list(zip((8, 18, 28, 38, 49, 66), (SITES[0], SITES[1], SITES[0], *SITES[2:])))
        plans = schedules(foam, water)
        self.assertEqual(plans["four"], water[:4])
        self.assertEqual(plans["water"], water)
        with self.assertRaisesRegex(ValueError, "oak targets"):
            schedules(foam, [*water[:2], (28, SITES[1]), *water[3:]])
        with self.assertRaisesRegex(ValueError, "oak targets"):
            schedules(foam, water[:5])

    def test_water_cannot_leave_the_tank_before_the_committed_step(self):
        approach = "WARDEN tick=601 staff=1 stock=4 fetching=False phase=Approaching loaded=True reason=None status=Responding"
        empty = "WARDEN tick=602 staff=1 stock=4 fetching=False phase=Returning loaded=False reason=Applied status=Responding"
        station_draws("\n".join([approach, approach, empty]), [602])
        early = empty.replace("tick=602", "tick=601").replace("reason=Applied", "reason=None")
        with self.assertRaisesRegex(ValueError, "station draw"):
            station_draws("\n".join([approach, early, empty]), [602])

    def test_unstaffed_station_is_only_allowed_before_the_trip(self):
        vacant = "WARDEN tick=601 staff=0 stock=4 fetching=False phase=- loaded=False reason=- status=Waiting"
        pickup = "WARDEN tick=601 staff=1 stock=4 fetching=False phase=Approaching loaded=True reason=None status=Responding"
        empty = "WARDEN tick=602 staff=1 stock=4 fetching=False phase=Returning loaded=False reason=Applied status=Responding"
        station_draws("\n".join([vacant, pickup, empty]), [602])
        with self.assertRaisesRegex(ValueError, "unstaffed"):
            station_draws("\n".join([pickup, vacant, empty]), [602])

    def test_sixth_tank_requires_an_empty_station_then_refill_then_pickup(self):
        ticks = [605, 615, 625, 635, 646, 663]
        rows = []
        for t, stock in zip(ticks, (4, 3, 2, 1, 0, 4)):
            rows.extend([
                f"WARDEN tick={t-1} staff=1 stock={stock} fetching=False phase=Applying loaded=True reason=None status=Responding",
                f"WARDEN tick={t} staff=1 stock={stock} fetching=False phase=Returning loaded=False reason=Applied status=Responding",
            ])
        rows[10:10] = [
            "WARDEN tick=650 staff=1 stock=0 fetching=True phase=Idle loaded=False reason=NoWater status=Fetching",
            "WARDEN tick=657 staff=1 stock=5 fetching=False phase=Fetching loaded=False reason=None status=Responding",
            "WARDEN tick=657 staff=1 stock=4 fetching=False phase=Approaching loaded=True reason=None status=Responding",
        ]
        station_draws("\n".join(rows), ticks)
        for index in (10, 11, 12):
            with self.assertRaisesRegex(ValueError, "mid-fire refill"):
                station_draws("\n".join(rows[:index] + rows[index+1:]), ticks)
        with self.assertRaisesRegex(ValueError, "station draw"):
            station_draws("\n".join(rows[:-1]), ticks)
        with self.assertRaisesRegex(ValueError, "mid-fire refill"):
            station_draws("\n".join(rows).replace("tick=657", "tick=664"), ticks)

    def test_replay_requires_the_same_assemblies_and_shader(self):
        with TemporaryDirectory() as directory:
            left, right = Path(directory) / "probe", Path(directory) / "replay"
            files = ["Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll", "ComputeShaders/wildfire_compute_mac"]
            for folder in (left, right):
                for file in files:
                    (folder / file).parent.mkdir(parents=True, exist_ok=True)
                    (folder / file).write_bytes(b"original")
            same_build(left, right)
            for file in files:
                (right / file).write_bytes(b"different")
                with self.assertRaisesRegex(ValueError, "Different gameplay builds"):
                    same_build(left, right)
                (right / file).write_bytes(b"original")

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
