import struct
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from foam import loaded_warden, verify_tanks
from warden_sprays import committed_ticks, receipts, verify_impacts


def trial(cancel=False):
    log = []
    stock = 5

    def observe(tick, phase, full, reason="Applied"):
        log.append(f"WARDEN tick={tick} staff=1 stock={stock} fetching=False phase={phase} loaded={full} reason={reason} panel=label")

    def spray(tick, kind):
        phase = "Retargeting" if kind == "Foam" else "Returning"
        log.append(f'wildfire_warden beaver=one phase={phase} cell=123 status="{kind} applied"')
        log.append(f"wildfire_timberborn_runtime_dispatched game_update_id=0 tick={tick} delta_count=1")
        if kind == "Foam":
            observe(tick, "Approaching", True, "None")
        else:
            observe(tick, phase, False)

    for trip in range(5 + int(cancel)):
        tick = 10 * trip
        stock -= 1
        if trip < 4:
            spray(tick, "Foam")
            if cancel and trip == 1:
                observe(tick+1, "Returning", True, "TargetUnavailable")
                stock += 1
                observe(tick+2, "Fetching", False, "None")
                continue
        spray(tick+5, "Water")
    return "\n".join(log)


class WardenCheckpointTest(unittest.TestCase):
    def read(self, change=None):
        worker = {
            "Inventory:Wildfire.WardenEquipment": {"Storage": {"Goods": [{"Good": "Water", "Amount": 1}]}},
            "Wildfire.WardenExecutor": {"Phase": 2, "Cell": 269249, "Station": "post:WardenStation"},
            "Wildfire.WardenSprayer": {"Primed": True},
            "Worker": {"Workplace": "post"},
            "BehaviorManager": {"RunningExecutorId": "WardenExecutor", "RunningBehavior": "one:WardenBehavior",
                                "ReturnToBehavior": False, "RunningExecutorElapsedTime": 0.6},
            "Character": {"Position": {"X": 64, "Y": 16, "Z": 65}},
            "Walker": {"CurrentDestination": {"Position": {"X": 65, "Y": 16, "Z": 57}}},
        }
        if change:
            component, key, value = change
            worker[component][key] = value
        return loaded_warden([
            {"Id": "post", "Template": "Wildfire.WardenStation.IronTeeth", "Components": {"Wildfire.WardenStation": {}}},
            {"Id": "one", "Template": "BeaverAdult", "Components": worker},
        ], primed=True)

    def test_tank_cannot_stand_in_for_an_owned_job(self):
        self.assertEqual(self.read().actor, "one")
        for change in (
            ("Worker", "Workplace", "elsewhere"),
            ("Wildfire.WardenExecutor", "Station", "other:WardenStation"),
            ("BehaviorManager", "RunningBehavior", "other:WardenBehavior"),
            ("BehaviorManager", "RunningExecutorId", "WaitExecutor"),
            ("BehaviorManager", "ReturnToBehavior", True),
        ):
            with self.subTest(change=change), self.assertRaisesRegex(ValueError, "stations|running job"):
                self.read(change)

    def test_same_tank_and_target_do_not_hide_movement_or_a_reset_clock(self):
        before = self.read()
        for change in (("Character", "Position", {}), ("Walker", "CurrentDestination", {}),
                       ("BehaviorManager", "RunningExecutorElapsedTime", 0)):
            with self.subTest(change=change):
                self.assertNotEqual(before, self.read(change))


class PlayerReceipts(unittest.TestCase):
    def test_requires_adjacent_samples_and_a_completed_dispatch(self):
        shot = 'wildfire_warden beaver=one phase=Returning cell=8 status="Water applied"'
        log = f"INCIDENT tick=3 flames=1\n{shot}\nINCIDENT tick=4 flames=0"
        self.assertEqual(committed_ticks(log, player_steps={4}), [4])
        for bad in (log.replace("tick=3", "tick=2"), log.replace(shot, shot + "\n" + shot),
                    log.split("\n", 1)[1], log.rsplit("\n", 1)[0]):
            with self.assertRaises(ValueError):
                committed_ticks(bad, player_steps={4})
        with self.assertRaises(ValueError):
            committed_ticks(log, player_steps={3})
        with self.assertRaises(ValueError):
            committed_ticks(log)


class TankTest(unittest.TestCase):
    def check(self, log):
        verify_tanks(log, receipts(log), committed_ticks(log))

    def test_delivery_can_retarget_between_rendered_samples(self):
        self.check(trial())
        self.check(trial(cancel=True))

    def test_abort_cannot_hide_lost_water(self):
        with self.assertRaisesRegex(ValueError, "verified return"):
            self.check(trial(True).replace("tick=12 staff=1 stock=4", "tick=12 staff=1 stock=3"))

    def test_no_water_returned_by_foam_application(self):
        with self.assertRaisesRegex(ValueError, "equipment balance"):
            self.check(trial().replace("tick=0 staff=1 stock=4", "tick=0 staff=1 stock=5"))


class ImpactTest(unittest.TestCase):
    def check(self, previous=8, before=(1 << 13) | 1, after=1 << 10, tick=9, tail=b""):
        with TemporaryDirectory() as name:
            folder = Path(name)
            log = f"INCIDENT tick={previous} flames=1\nINCIDENT tick=9 flames=0"
            (folder / "fire-cells.bin").write_bytes(
                struct.pack("<qiHi", previous, 7, before, -1) + struct.pack("<qiHi", 9, 7, after, -1) + tail)
            verify_impacts(folder, log, [tick], [7])

    def test_trace_cannot_silently_drop_the_final_sample(self):
        with self.assertRaisesRegex(ValueError, "Unreported"):
            self.check(tail=struct.pack("<qi", 10, -1))

    def test_spray_quenches_and_wets_its_target(self):
        self.check()
        with self.assertRaisesRegex(ValueError, "No flame"):
            self.check(before=15)
        with self.assertRaisesRegex(ValueError, "Spent target"):
            self.check(before=0x71f0)
        with self.assertRaisesRegex(ValueError, "No wet impact"):
            self.check(after=15)
        with self.assertRaisesRegex(ValueError, "No wet impact"):
            self.check(after=(1 << 13) | (1 << 10))

    def test_both_sides_of_the_commit_must_be_observed(self):
        with self.assertRaisesRegex(ValueError, "pre-spray"):
            self.check(previous=7)
        with self.assertRaisesRegex(ValueError, "Missing spray"):
            self.check(tick=10)
