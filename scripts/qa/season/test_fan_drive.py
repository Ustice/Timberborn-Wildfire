import json
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from zipfile import ZipFile

from fan import audit
from fan_drive import shared_drive, street_drive
from rebuild import world


def save(path, credit, paused, *, wheel="wheel", fan="fan", machine="load", workers=None,
         missing=None):
    entities = [
        {"Template": "Numbercruncher.IronTeeth", "Id": machine, "Components": {}},
        {"Template": "LargePowerWheel.IronTeeth", "Id": wheel,
         "Components": {"PausableBuilding": {"Paused": paused}}},
        {"Template": "Wildfire.SmokeFan.IronTeeth", "Id": fan,
         "Components": {"Wildfire.SmokeFan": {"Fraction": credit}}},
    ]
    if workers is None:
        workers = 0 if paused else 4
    for i in range(workers):
        parts = {"Worker": {"Workplace": wheel}, "Enterer": {"CurrentBuilding": wheel},
                 "BehaviorManager": {"RunningBehavior": wheel + ":WorkWorkplaceBehavior",
                                     "RunningExecutorId": "WorkExecutor"}}
        if i == 0 and missing:
            del parts[missing]
        entities.append({"Template": "BeaverAdult", "Id": f"actor-{i}", "Components": parts})
    with ZipFile(path, "w") as archive:
        archive.writestr("world.json", json.dumps({"Entities": entities, "Singletons": {"WildfireRuntime": {}}}))


class FanDriveTest(TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.trial = Path(tmp.name)
        self.partial = self.trial / "partial.timber"
        self.after = self.trial / "after.timber"
        save(self.partial, 90, True)
        save(self.after, 180, False)
        self.log = self.trial / "game.log"
        self.mode = self.trial / "fan"
        self.mode.write_text("resume")
        self.held = "FAN held=4 credit=90 power=0"
        self.shared = "FAN shared supply=300 demand=550 fan=50 load=500 power=545"
        self.resumed = f"FAN start credit=90 rotor=(0,0,0)\n{self.held}\n{self.shared} before=90 after=180\n"
        self.log.write_text(self.resumed)

    def test_adjacent_fan_has_its_own_credit_even_when_original_holds_a_partial_stroke(self):
        save(self.after, 125, False)
        _, entities = world(self.after)
        for x, y in [(69, 58), (70, 58), (71, 58), (72, 58), (70, 59), (70, 60)]:
            block = dict(Coordinates=dict(X=x, Y=y, Z=16))
            entities[x, y] = dict(Template="Path", Components=dict(BlockObject=block))
        start = street_drive(entities)
        parked = entities[start.original_fan]["Components"]
        parked["PausableBuilding"] = dict(Paused=True)
        parked["BlockObject"] = dict(Coordinates=dict(X=70, Y=56, Z=16))
        fresh = {"Wildfire.SmokeFan": dict(Fraction=0), "BlockObject": dict(Coordinates=dict(X=69, Y=56, Z=16))}
        entities["new"] = dict(Id="new", Template="Wildfire.SmokeFan.IronTeeth", Components=fresh)
        self.assertEqual(street_drive(entities, parked_credit=start.credit).credit, 0)
        parked["Wildfire.SmokeFan"]["Fraction"] = 0
        with self.assertRaisesRegex(ValueError, "Parked fan"):
            street_drive(entities, parked_credit=start.credit)

    def test_pause_and_resume_keep_the_fraction_even_when_supply_changes(self):
        self.mode.write_text("share")
        self.log.write_text(f"FAN start credit=0 rotor=(0,0,0)\n{self.shared} before=0 after=90\n{self.held}\n")
        self.assertEqual(audit(self.trial, None), dict(before=0, after=90))
        self.mode.write_text("resume")
        self.log.write_text(self.resumed)
        self.assertEqual(audit(self.trial, self.partial), dict(before=90, after=180))
        boosted = self.resumed.replace("supply=300", "supply=315").replace("power=545", "power=573")
        self.log.write_text(boosted.replace("after=180", "after=236"))
        save(self.after, 236, False)
        self.assertEqual(audit(self.trial, self.partial), dict(before=90, after=236))

    def test_resuming_requires_four_workers_inside_and_working_on_the_wheel(self):
        for change in (dict(workers=3), dict(missing="Worker"), dict(missing="Enterer"),
                       dict(missing="BehaviorManager")):
            with self.subTest(change=change):
                save(self.after, 180, False, **change)
                with self.assertRaisesRegex(ValueError, "crew"):
                    audit(self.trial, self.partial)

    def test_four_assignments_and_four_occupants_must_refer_to_the_same_workers(self):
        _, entities = world(self.after)
        occupant = entities["actor-0"]["Components"].pop("Enterer")
        entities["visitor"] = {"Template": "BeaverAdult", "Components": {"Enterer": occupant}}
        with self.assertRaisesRegex(ValueError, "crew"):
            shared_drive(entities)

    def test_worker_must_be_running_the_wheels_own_job(self):
        for key, value in (("RunningBehavior", "other:WorkWorkplaceBehavior"), ("RunningExecutorId", "WalkExecutor")):
            _, entities = world(self.after)
            entities["actor-1"]["Components"]["BehaviorManager"][key] = value
            with self.subTest(key=key), self.assertRaisesRegex(ValueError, "crew"):
                shared_drive(entities)

    def test_replacements_cannot_inherit_the_recorded_fraction(self):
        for device in ("wheel", "fan", "machine"):
            with self.subTest(replaced=device):
                save(self.after, 180, False, **{device: "replacement"})
                with self.assertRaisesRegex(ValueError, "equipment"):
                    audit(self.trial, self.partial)

    def test_pausing_the_wheel_releases_the_crew(self):
        save(self.partial, 90, True, workers=1)
        with self.assertRaisesRegex(ValueError, "paused wheel"):
            audit(self.trial, self.partial)

    def test_fraction_requires_one_overloaded_stroke_and_four_stopped_steps(self):
        for reason, change in [("Fraction", ("start credit=90", "start credit=0")),
                               ("share of power", ("power=545", "power=1000")),
                               ("overloaded wheel", ("supply=300", "supply=550")),
                               ("overloaded wheel", ("supply=300", "supply=0")),
                               ("overloaded wheel", ("demand=550", "demand=650")),
                               ("overloaded wheel", ("load=500", "load=600")),
                               ("stroke after load", ("after=180", "after=90")),
                               ("shared stroke", ("held=4", "held=1"))]:
            self.log.write_text(self.resumed.replace(*change))
            with self.assertRaisesRegex(ValueError, reason):
                audit(self.trial, self.partial)
        self.log.write_text(self.resumed)
        save(self.after, 90, False)
        with self.assertRaisesRegex(ValueError, "stroke after load"):
            audit(self.trial, self.partial)
        save(self.partial, 90, False)
        with self.assertRaisesRegex(ValueError, "wheel"):
            audit(self.trial, self.partial)
