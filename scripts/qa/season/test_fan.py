import json
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from zipfile import ZipFile

from fan import audit, check_strokes, circuit, compare, passages, warehouse_fire, records, score, windows


class FanTest(TestCase):
    def log(self, power):
        return "\n".join(
            f"FAN sample={i} tick={i + 10} revision={i + 4} power={power} angle={10 if power else 0} "
            f"reach=6 grade=5 source=68,58,17 emitted={5 if i < 30 and i % 5 == 0 else 0} near=2 downstream=1 "
            f"outlet={3 if i == 4 else 0},0 road=0,{3 if i == 5 else 0},0,0"
            for i in range(31))

    def samples(self, power=1000):
        return list(records(self.log(power)))

    def test_fire_needs_actual_burning_fuel_and_no_injected_smoke(self):
        fire = [dict(fire=i, fuel=4, burning=0, hot=0, smoky=0, gas=0, heat=0, water=3) for i in range(31)]
        with self.assertRaisesRegex(ValueError, "did not burn"):
            warehouse_fire(fire)
        fire[1].update(burning=2, smoky=1, heat=15, water=0)
        fire[-1].update(fuel=0)
        with self.assertRaisesRegex(ValueError, "produces smoke"):
            warehouse_fire(fire)
        fire[1].update(gas=5)
        self.assertEqual(warehouse_fire(fire), dict(burning=1, heatSamples=0, smokeSamples=1))
        samples = self.samples()
        for row in samples:
            row.update(source=[68, 58, 16], grade=0)
        with self.assertRaisesRegex(ValueError, "smoke dose"):
            score(samples, True, 0, fire_lane=70)
        for row in samples:
            row.update(emitted=0)
        self.assertEqual(score(samples, True, 0, fire_lane=70)["outlet"], 1)

    def test_short_outlet_reaches_the_discharge_only_in_near_lane(self):
        samples = self.samples()
        for row in samples:
            row.update(reach=3, downstream=0, source=[68, 58, 16], grade=0, emitted=0)
        self.assertEqual(score(samples, True, 0, fire_lane=69)["reach"], 3)
        with self.assertRaisesRegex(ValueError, "reach"):
            score(samples, True, 0, fire_lane=70)
        samples[2]["downstream"] = 8
        with self.assertRaisesRegex(ValueError, "Impossible smoke"):
            score(samples, True, 0, fire_lane=69)

    def test_direction_depends_on_when_smoke_reaches_each_tile(self):
        # Tile zero closes right after an eastbound traveler has left it.
        road = [[0] * 4 for _ in range(5)]
        road[4][0] = 3
        self.assertEqual(windows(road, 1), 1)
        self.assertEqual(windows(road, -1), 0)

    def test_count_actual_passages_separately_from_possible_starts(self):
        rows = []
        for tick in range(32):
            for actor, trip in enumerate([[69, 70, 70, 71, 72, 71, 70, 69], [69, 70, None, 71, 72],
                                          [69, 71, 72], [72, 71, 70]]):
                x = trip[tick] if tick < len(trip) else None
                tile = f"{x},58,16" if x else "-"
                site = "TaintedSmoke" if tick == 1 else "Clear"
                if actor == 1 and tick == 2:
                    tile, site = "70,59,16", "Smoke"
                rows.append(f"{tick}\t{actor}\t{tile}\t{site}")
        ticks = list(range(31))
        self.assertEqual(passages(rows, ticks), dict(east=1, west=1, roadSamples=18, roadExposed=4,
                                                    outletSamples=1, outletExposed=1,
                                                    spans=dict(east=2, west=1)))
        with self.assertRaisesRegex(ValueError, "Traffic missing"):
            passages(rows[4:], ticks)

    def test_checks_each_treatment_and_counts_exposure_beyond_the_crossing(self):
        for power in [0, 1000]:
            self.assertEqual(score(self.samples(power), power > 0, 5),
                             dict(reach=6, near=62, downstream=31, blocked=1, outlet=1, east=26, west=26,
                                  toWheel=25, fromWheel=24))

    def test_sustained_source_requires_all_three_cells_and_a_clearance_window(self):
        rows = self.samples()
        for i, row in enumerate(rows):
            row.update(radius=1, emitted=5 if i < 22 and i % 2 == 0 else 0)
        self.assertEqual(score(rows, True, 5, wide=True)["near"], 62)
        for i, key, value, reason in [(7, "radius", 0, "width"), (20, "emitted", 0, "dose"),
                                      (22, "emitted", 5, "dose")]:
            with self.assertRaisesRegex(ValueError, reason):
                score([s if j != i else {**s, key: value} for j, s in enumerate(rows)], True, 5, wide=True)
        with self.assertRaisesRegex(ValueError, "width"):
            score(rows, True, 5)

    def test_rejects_unmatched_streets_or_false_power(self):
        for key, value, reason in [("emitted", 5, "dose"), ("revision", 30, "Skipped"), ("tick", 55, "Skipped"),
                                   ("grade", 0, "grade"), ("reach", 7, "Outlet"),
                                   ("power", 0, "power"), ("outlet", [-1, 0], "outlet"), ("outlet", [0], "outlet"),
                                   ("source", [70, 58, 17], "upwind"), ("downstream", 29, "smoke reading")]:
            with self.subTest(key=key):
                rows = self.samples()
                rows[3][key] = value
                with self.assertRaisesRegex(ValueError, reason):
                    score(rows, True, 5)
        stopped = self.samples(0)
        stopped[-1]["angle"] = 1
        with self.assertRaisesRegex(ValueError, "Rotor"):
            score(stopped, False, 5)

    def test_shared_automation_checks_the_sensor_and_the_shaft_independently(self):
        def sample(i, hp):
            return dict(circuit=i, smoke=3 if i in (4, 20) else 0, signal=int(i in (4, 20)),
                        input=hp, supply=315, demand=500 + hp, credit=0)
        fixed = [sample(i, 50) for i in range(31)]
        auto = [sample(i, 50 if i in (5, 21) else 0) for i in range(31)]
        self.assertEqual(circuit(fixed, False, 0), [573] * 31)
        self.assertEqual(circuit(auto, True, 0), [0] * 5 + [573] + [0] * 15 + [573] + [0] * 9)
        thin = [dict(row, smoke=row["signal"], taint=5 * row["signal"]) for row in auto]
        self.assertEqual(circuit(thin, True, 0, taint=True), circuit(auto, True, 0))
        with self.assertRaisesRegex(ValueError, "output"):
            circuit(thin, True, 0)
        with self.assertRaisesRegex(ValueError, "contamination"):
            circuit(auto, True, 0, taint=True)
        with self.assertRaisesRegex(ValueError, "automatic"):
            circuit(auto[:21] + [sample(21, 0)] + auto[22:], True, 0)
        with self.assertRaisesRegex(ValueError, "Fixed"):
            circuit(auto, False, 0)
        with self.assertRaisesRegex(ValueError, "automatic"):
            circuit(fixed, True, 0)
        with self.assertRaisesRegex(ValueError, "credit"):
            circuit(auto, True, 146)
        for key, value, reason in [("demand", 550, "load"), ("supply", 0, "load"),
                                   ("signal", 0, "output"), ("smoke", 2, "output")]:
            with self.assertRaisesRegex(ValueError, reason):
                circuit(auto[:4] + [{**auto[4], key: value}] + auto[5:], True, 0)

    def test_shared_wheel_uses_previous_smoke_and_current_power_even_at_restart(self):
        # The switch closes on the step after smoke reaches the intake.
        # The last two samples cover an empty line and a stopped wheel.
        samples = [dict(near=near, downstream=far, power=power) for near, far, power in
                   [(5, 0, 0), (2, 0, 573), (8, 4, 573), (0, 0, 573), (2, 0, 573), (2, 0, 0)]]
        rows = [dict(credit=value) for value in (584, 730, 876, 22, 22, 22)]
        check_strokes(samples, rows, 584)
        for i, wrong in enumerate((0, 584, 730, 876, 168, 168)):
            with self.subTest(i=i), self.assertRaisesRegex(ValueError, "credit"):
                check_strokes(samples, rows[:i] + [dict(credit=wrong)] + rows[i+1:], 584)
        for near, far in [(0, 1), (8, 7)]:
            with self.assertRaisesRegex(ValueError, "open fan stroke"):
                check_strokes([dict(samples[0], near=near, downstream=far)] + samples[1:], rows, 584)

    def test_warehouse_compares_the_same_fire_with_continuous_automatic_and_idle_fans(self):
        def readings(threshold, fixed=False):
            rows = []
            for i in range(31):
                smoke = 4 if 3 <= i < 25 else 2 if i == 25 else 0
                signal = int(smoke >= threshold)
                hp = 50 if fixed or signal else 0
                rows.append(dict(circuit=i, smoke=smoke, taint=0, signal=signal, input=hp,
                                 supply=315, demand=500 + hp, credit=0))
            return rows

        automatic = readings(3)
        self.assertEqual(circuit(automatic, True, 0, fire_threshold=3), [0]*3 + [573]*22 + [0]*6)
        self.assertEqual(circuit(readings(3, True), False, 0, fire_threshold=3), [573]*31)
        self.assertEqual(circuit(readings(7), True, 0, fire_threshold=7), [0]*31)
        with self.assertRaisesRegex(ValueError, "sensor output"):
            circuit(automatic, True, 0, fire_threshold=7)
        with self.assertRaisesRegex(ValueError, "supply did not follow"):
            circuit(readings(3, True), True, 0, fire_threshold=3)
        with self.assertRaisesRegex(ValueError, "missed the sensor"):
            circuit([dict(row, smoke=0) for row in readings(7)], True, 0, fire_threshold=7)

    def test_compare_checks_reload_and_same_package_and_colony(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            def save(path, stopped=False, wheel_paused=False, operator="worker"):
                entities = [
                    {"Template": "LargePowerWheel.IronTeeth", "Id": "wheel",
                     "Components": {"PausableBuilding": {"Paused": wheel_paused}}},
                    {"Template": "Wildfire.SmokeFan.IronTeeth", "Id": "fan",
                     "Components": {"Wildfire.SmokeFan": {"Fraction": 125}, "PausableBuilding": {"Paused": stopped}}},
                    {"Template": "BeaverAdult", "Id": "other", "Components": {"Worker": {"Workplace": "wheel"}}},
                    {"Template": "BeaverAdult", "Id": operator, "Components": {"Worker": {"Workplace": "wheel"}}},
                ]
                for x, y in [(69, 58), (70, 58), (71, 58), (72, 58), (70, 59), (70, 60)]:
                    pos = {"X": x, "Y": y, "Z": 16}
                    entities.append({"Template": "Path", "Id": f"{x},{y}", "Components": {"BlockObject": {"Coordinates": pos}}})
                with ZipFile(path, "w") as archive:
                    archive.writestr("world.json", json.dumps({"Entities": entities, "Singletons": {"WildfireRuntime": {}}}))
            save(root / "wheel.timber")
            data = (root / "wheel.timber").read_bytes()
            run, stop = root / "run", root / "stop"
            for trial in run, stop:
                (trial / "copy").mkdir(parents=True)
                (trial / "copy" / (trial.name + ".timber")).write_bytes(data)
                save(trial / "after.timber", stopped=trial == stop)
                (trial / "player-dispatch.tsv").write_text("".join(f"{3*i}\t{i}\n" for i in range(7, 41)))
                (trial / "wind.tsv").write_text("".join(f"{i}\t1\t0\t0.6\n" for i in range(7, 41)))
                (trial / "fan").write_text(trial.name)
                (trial / "steam-build.json").write_text('{"build":"same"}')
                (trial / "player-package.json").write_text('{"Scripts/Wildfire.Core.dll":"a"}')
                (trial / "game.log").write_text("FAN start credit=125 rotor=(1,2,3)\n" +
                                                self.log(1000 if trial == run else 0))
            self.assertEqual(set(compare(run, stop)), {"run", "stop"})
            after = stop / "after.timber"
            save(after, stopped=True, wheel_paused=True)
            with self.assertRaisesRegex(ValueError, "wheel state"):
                compare(run, stop)
            save(after, stopped=True, operator="replacement")
            with self.assertRaisesRegex(ValueError, "crew changed"):
                compare(run, stop)
            save(after)
            with self.assertRaisesRegex(ValueError, "fan state"):
                compare(run, stop)
            save(after, stopped=True)
            wind = stop / "wind.tsv"
            original_wind = wind.read_text()
            wind.write_text(original_wind.replace("15\t1\t0", "15\t0\t1"))
            with self.assertRaisesRegex(ValueError, "wind during plume"):
                compare(run, stop)
            wind.write_text(original_wind)
            trace = run / "traffic"
            trace.write_text("1")
            with self.assertRaisesRegex(ValueError, "traffic instrumentation"):
                compare(run, stop)
            trace.unlink()
            log = stop / "game.log"
            original = log.read_text()
            log.write_text(original.replace("credit=125", "credit=0"))
            with self.assertRaisesRegex(ValueError, "Fraction"):
                compare(run, stop)
            log.write_text(original.replace("road=0,3,0,0", "road=0,0,0,0"))
            with self.assertRaisesRegex(ValueError, "baseline"):
                compare(run, stop)
            log.write_text(original)
            (stop / "copy" / "stop.timber").write_bytes(data + b"different")
            with self.assertRaisesRegex(ValueError, "settlements"):
                compare(run, stop)
            (stop / "player-package.json").write_text('{"Scripts/Wildfire.Core.dll":"b"}')
            with self.assertRaisesRegex(ValueError, "packages"):
                compare(run, stop)

    def test_real_shortage_requires_saved_wheel_and_nonzero_fraction_across_reload(self):
        def save(path, credit, paused):
            entities = [
                {"Template": "Numbercruncher.IronTeeth"},
                {"Template": "LargePowerWheel.IronTeeth", "Components": {"PausableBuilding": {"Paused": paused}}},
                {"Template": "Wildfire.SmokeFan.IronTeeth", "Components": {"Wildfire.SmokeFan": {"Fraction": credit}}},
            ]
            with ZipFile(path, "w") as archive:
                archive.writestr("world.json", json.dumps({"Entities": entities}))

        with TemporaryDirectory() as tmp:
            trial = Path(tmp)
            partial, after = trial / "partial.timber", trial / "after.timber"
            save(partial, 90, True)
            save(after, 180, False)
            held = "FAN held=4 credit=90 power=0"
            shared = "FAN shared supply=300 demand=550 fan=50 load=500 power=545"
            log = trial / "game.log"
            (trial / "fan").write_text("share")
            log.write_text(f"FAN start credit=0 rotor=(0,0,0)\n{shared} before=0 after=90\n{held}\n")
            self.assertEqual(audit(trial, None), dict(before=0, after=90))
            (trial / "fan").write_text("resume")
            resumed = f"FAN start credit=90 rotor=(0,0,0)\n{held}\n{shared} before=90 after=180\n"
            log.write_text(resumed)
            self.assertEqual(audit(trial, partial), dict(before=90, after=180))
            # A different crew can supply a different fraction after reloading.
            boosted = resumed.replace("supply=300", "supply=315").replace("power=545", "power=573")
            log.write_text(boosted.replace("after=180", "after=236"))
            save(after, 236, False)
            self.assertEqual(audit(trial, partial), dict(before=90, after=236))
            save(after, 180, False)
            for reason, change in [("Fraction", ("start credit=90", "start credit=0")),
                                   ("share of power", ("power=545", "power=1000")),
                                   ("overloaded wheel", ("supply=300", "supply=550")),
                                   ("overloaded wheel", ("supply=300", "supply=0")),
                                   ("overloaded wheel", ("demand=550", "demand=650")),
                                   ("overloaded wheel", ("load=500", "load=600")),
                                   ("stroke after load", ("after=180", "after=90")),
                                   ("shared stroke", ("held=4", "held=1"))]:
                log.write_text(resumed.replace(*change))
                with self.assertRaisesRegex(ValueError, reason):
                    audit(trial, partial)
            log.write_text(resumed)
            save(after, 90, False)
            with self.assertRaisesRegex(ValueError, "stroke after load"):
                audit(trial, partial)
            save(partial, 90, False)
            with self.assertRaisesRegex(ValueError, "wheel"):
                audit(trial, partial)
